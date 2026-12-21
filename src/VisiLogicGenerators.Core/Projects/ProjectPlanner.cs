using VisiLogicGenerators.Core.DataTables;
using VisiLogicGenerators.Core.HmiDisplays;
using VisiLogicGenerators.Core.Reporting;
using VisiLogicGenerators.Core.Subroutines;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Czyste planowanie zmian projektu: numeracja, GUID-y, remapowanie wywołań i walidacje bez dostępu do bazy Jet.</summary>
public static partial class ProjectPlanner
{
    /// <summary>Górna granica identyfikatorów 16-bitowych w bazie projektu.</summary>
    public const int MaxId = 65535;

    /// <summary>Pierwszy numer sekwencji szczebli dopisywanych do istniejących funkcji (potem renumeracja w writerze).</summary>
    public const int AppendSequenceBase = 30000;

    /// <summary>Maksymalna liczba krzywych obsługiwana przez property bag elementu trendu.</summary>
    // [OSTRZEŻENIA I KONSEKWENCJE]
    // Szablon templates\trend_propertybag.bin z VisiLogic ma rekordy tylko dla krzywych 1..3 (color_n, curveid_n, name_n);
    // większa liczba przeszłaby plan i wywróciła zapis w HmiPropertyBag.Rewrite.
    public const int MaxBagCurves = 3;

    // [ARCHITEKTURA I ADR]
    // Planner jest czysty: dostaje manifest i snapshot, zwraca plan z ustaleniami PRJ0xx. Zapis do bazy robi wyłącznie
    // ProjectWriter, więc wszystkie reguły da się sprawdzić testami bez Jet.
    public static ProjectPlan Plan(ResolvedProjectManifest manifest, ProjectSnapshot snapshot, ProjectPlanOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(snapshot);
        return new Builder(manifest, snapshot, options ?? new ProjectPlanOptions(CanCreateFunctions: true, IsTemplateMode: false)).Build();
    }

    private sealed class OperandState(int type, int address)
    {
        public int Type { get; } = type;

        public int Address { get; } = address;

        public int AddressingType { get; set; } = 1;

        public int FormatView { get; set; } = 3;

        public string Current { get; set; } = string.Empty;

        public string? Description { get; set; }

        public decimal? PowerUp { get; set; }

        public int Enable { get; set; }

        public bool IsNew { get; set; }

        public bool Dirty { get; set; }
    }

    private sealed partial class Builder
    {
        private readonly ResolvedProjectManifest _manifest;
        private readonly ProjectSnapshot _snapshot;
        private readonly ProjectPlanOptions _options;
        private readonly List<ToolIssue> _issues = [];

        private readonly Dictionary<(int, int), OperandState> _operands = [];
        private readonly List<OperandState> _operandOrder = [];
        private readonly Dictionary<(int, int), string> _existingOperands = [];
        private readonly Dictionary<decimal, int> _constants = [];
        private readonly HashSet<(int, int)> _written;
        private readonly HashSet<(int, int)> _writeWarned = [];
        private readonly HashSet<int> _touchWarned = [];
        private readonly Dictionary<string, int> _funcIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _newNames = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, int> _appendCounters = [];

        private readonly List<PlannedFunction> _functions = [];
        private readonly List<PlannedDisplay> _displays = [];
        private readonly List<PlannedHmiElement> _elements = [];
        private readonly List<PlannedHmiOperand> _hmiOperands = [];
        private readonly List<PlannedJump> _jumps = [];
        private readonly List<PlannedTrend> _trends = [];
        private readonly List<VlxPlan> _exports = [];
        private readonly List<string> _skipped = [];

        private int _nextConstant;
        private int _nextStrip;
        private int _nextElement;
        private int _nextRiseFall;
        private int _nextFunc;
        private int _nextGuid;
        private int _nextPage;
        private int _nextHmiElement;
        private bool _bagTemplateReported;
        private int _rungsAppended;

        public Builder(ResolvedProjectManifest manifest, ProjectSnapshot snapshot, ProjectPlanOptions options)
        {
            _manifest = manifest;
            _snapshot = snapshot;
            _options = options;
            _written = new HashSet<(int, int)>(snapshot.WrittenOperands.Select(w => (w.Type, w.Address)));

            foreach (var function in snapshot.Functions)
            {
                _funcIds.TryAdd(function.Name, function.FuncId);
            }

            foreach (var operand in snapshot.Operands)
            {
                _existingOperands[(operand.Type, operand.Address)] = operand.Description ?? string.Empty;
            }

            foreach (var constant in snapshot.Constants)
            {
                _constants.TryAdd(constant.Value, constant.Address);
            }

            _nextConstant = snapshot.Constants.Count == 0 ? 0 : snapshot.Constants.Max(c => c.Address) + 1;
            _nextStrip = snapshot.MaxStripId + 1;
            _nextElement = snapshot.MaxElementId + 1;
            _nextRiseFall = snapshot.MaxRiseFallId + 1;
            _nextFunc = snapshot.MaxFuncId + 1;
            _nextGuid = snapshot.MaxGuid + 1;
            _nextPage = snapshot.MaxPageId + 1;
            _nextHmiElement = snapshot.MaxHmiElementId + 1;
        }

        public ProjectPlan Build()
        {
            PlanOperands();
            PlanHardware();
            PrepareLadder();
            PlanNewSubroutines();
            PlanAppends();
            PlanLadder();
            PlanDisplayOperations();
            PlanDisplays();
            PlanTrends();
            FinalizeHardware();
            CheckIdRanges();
            CheckSchemaFeatures();

            var operands = _operandOrder
                .Where(s => s.IsNew || s.Dirty)
                .Select(s => new PlannedOperandChange(
                    s.Type, s.Address, s.AddressingType, s.IsNew ? s.Description ?? string.Empty : s.Description, s.PowerUp, s.Enable, s.FormatView, s.IsNew))
                .ToList();

            var stats = new ProjectPlanStats(
                operands.Count(o => o.IsNew),
                operands.Count(o => !o.IsNew),
                _functions.Count(f => f.IsNew),
                _exports.Count,
                _rungsAppended,
                _displays.Count,
                _elements.Count,
                _trends.Count,
                _manifest.DataTables.Count,
                _ladderStats.Deleted,
                _ladderStats.Moved,
                _ladderStats.Inserted,
                _ladderStats.Replaced,
                _ladderStats.ElementsEdited,
                _skipped,
                _hwIoConfigurationChanged,
                _hwModulesAdded,
                _hwModulesRemoved,
                _hwAssignmentsSet,
                _hwAssignmentsRemoved,
                _hmiElementsEdited,
                _hmiEdits?.Removals.Count ?? 0,
                _hmiEdits?.Clones.Count ?? 0,
                _hmiEdits?.Renames.Count ?? 0,
                _ladderStats.CommentsChanged,
                _ladderStats.Transferred);

            return new ProjectPlan(
                operands, _functions, _displays, _elements, _hmiOperands, _jumps, _trends, _manifest.DataTables, _exports, _ladderEdits, _issues, stats, _hwPlan, _hmiEdits)
            {
                LadderTransfers = _ladderTransfers,
            };
        }

        private void Error(string code, string message, string? location = null) =>
            _issues.Add(new ToolIssue(ToolIssueSeverity.Error, code, message, location));

        private void Warning(string code, string message, string? location = null) =>
            _issues.Add(new ToolIssue(ToolIssueSeverity.Warning, code, message, location));

        private void Info(string code, string message, string? location = null) =>
            _issues.Add(new ToolIssue(ToolIssueSeverity.Info, code, message, location));

        private void CheckAddress(int address, string what, string? location)
        {
            if (address is < 0 or > HmiCodes.MaxOperandAddress)
            {
                Error(ProjectIssueCodes.OperandOutOfRange, $"{what}: adres {address} poza zakresem 0..{HmiCodes.MaxOperandAddress}.", location);
            }
        }

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Operand istnieje w LdrOperands tylko wtedy, gdy ktoś go opisał lub użył; Touch zakłada brakujący wpis (pusty opis)
        // i zbiera zmiany opisu oraz power-up istniejących. Nadpisanie niepustego opisu innym tekstem to ostrzeżenie PRJ012.
        private OperandState Touch(int type, int address, string? description, decimal? powerUp, int addressingType = 1, int formatView = 3, string? location = null)
        {
            var key = (type, address);
            if (!_operands.TryGetValue(key, out var state))
            {
                var exists = _existingOperands.TryGetValue(key, out var old);
                state = new OperandState(type, address)
                {
                    AddressingType = addressingType,
                    FormatView = formatView,
                    IsNew = !exists,
                    Current = old ?? string.Empty,
                };
                _operands[key] = state;
                _operandOrder.Add(state);
            }

            if (!string.IsNullOrEmpty(description) && !string.Equals(description, state.Current, StringComparison.Ordinal))
            {
                if (!string.IsNullOrEmpty(state.Current))
                {
                    Warning(ProjectIssueCodes.DescriptionOverwritten, $"Operand typ {type} adres {address}: opis '{state.Current}' zastąpiono opisem '{description}'.", location);
                }

                state.Current = description;
                state.Description = description;
                state.Dirty = true;
            }

            if (powerUp.HasValue)
            {
                state.PowerUp = powerUp;
                state.Enable = powerUp.Value == 0m ? 0 : -1;
                state.Dirty = true;
            }

            return state;
        }

        private void TouchCall(int funcId, string name)
        {
            var key = (VlxOperandTypes.SubroutineCall, funcId);
            var known = _existingOperands.ContainsKey(key) || _operands.ContainsKey(key);
            Touch(VlxOperandTypes.SubroutineCall, funcId, known ? null : name, null, 6, 0);
        }

        private int GetConstant(decimal value)
        {
            if (_constants.TryGetValue(value, out var address))
            {
                return address;
            }

            address = _nextConstant++;
            _constants[value] = address;
            var state = new OperandState(VlxOperandTypes.Constant, address)
            {
                AddressingType = 2,
                FormatView = 3,
                Description = "\0",
                Current = "\0",
                PowerUp = value,
                Enable = 0,
                IsNew = true,
            };
            _operands[(VlxOperandTypes.Constant, address)] = state;
            _operandOrder.Add(state);
            return address;
        }

        private void PlanOperands()
        {
            for (var i = 0; i < _manifest.Operands.Count; i++)
            {
                var operand = _manifest.Operands[i];
                var location = $"operands, pozycja {i + 1}";
                CheckAddress(operand.Address, $"{operand.TypeName} {operand.Address}", location);
                Touch(operand.TypeCode, operand.Address, string.IsNullOrEmpty(operand.Description) ? null : operand.Description, operand.PowerUp, location: location);
            }
        }

        private static IEnumerable<VlxElementSpec> AllElements(VlxRungSpec rung) => rung.EnumerateElements();

        private void CheckBindings(VlxSubroutineSpec spec, string place)
        {
            for (var r = 0; r < spec.Rungs.Count; r++)
            {
                var location = $"{place}, rung {r + 1}";
                foreach (var element in AllElements(spec.Rungs[r]))
                {
                    foreach (var binding in element.Bindings)
                    {
                        var value = binding.Value;
                        if (value.IsConstant || value.TypeCode is VlxOperandTypes.Constant or VlxOperandTypes.SubroutineCall)
                        {
                            continue;
                        }

                        CheckAddress(value.Address, $"typ {value.TypeCode}", location);
                    }
                }
            }
        }

        private void CheckCalls(VlxSubroutineSpec spec, string place)
        {
            for (var r = 0; r < spec.Rungs.Count; r++)
            {
                foreach (var name in CallsOf(spec.Rungs[r]))
                {
                    if (!_funcIds.ContainsKey(name) && !_newNames.Contains(name))
                    {
                        Error(ProjectIssueCodes.CallTargetMissing, $"Wywołanie nieistniejącego podprogramu '{name}'.", $"{place}, rung {r + 1}");
                    }
                }
            }
        }

        private static IEnumerable<string> CallsOf(VlxRungSpec rung) =>
            AllElements(rung).Where(e => e.Opcode == VlxOpcode.CallSub).Select(e => e.MoreParamsText);

        private void CheckWrites(VlxSubroutineSpec spec, string place)
        {
            for (var r = 0; r < spec.Rungs.Count; r++)
            {
                foreach (var element in AllElements(spec.Rungs[r]))
                {
                    foreach (var binding in element.Bindings)
                    {
                        var value = binding.Value;
                        if (binding.OutIndex <= 0 || value.IsConstant || value.TypeCode is VlxOperandTypes.Constant or VlxOperandTypes.SubroutineCall)
                        {
                            continue;
                        }

                        var key = (value.TypeCode, value.Address);
                        if (!_written.Add(key) && _writeWarned.Add(key))
                        {
                            Warning(
                                ProjectIssueCodes.MultipleWrite,
                                $"Operand typ {value.TypeCode} adres {value.Address} jest zapisywany w więcej niż jednym miejscu programu.",
                                $"{place}, rung {r + 1}");
                        }
                    }
                }
            }
        }

        private static VlxSubroutineSpec Merge(VlxSubroutineSpec target, IEnumerable<VlxSubroutineSpec> appended)
        {
            var rungs = target.Rungs.ToList();
            var info = new Dictionary<(int TypeCode, int Address), VlxOperandInfo>(target.OperandInfo);
            foreach (var extra in appended)
            {
                rungs.AddRange(extra.Rungs);
                foreach (var (key, value) in extra.OperandInfo)
                {
                    info.TryAdd(key, value);
                }
            }

            return new VlxSubroutineSpec(target.Name, rungs, info);
        }

        private void PlanNewSubroutines()
        {
            foreach (var sub in _manifest.Subroutines)
            {
                _newNames.Add(sub.Name);
            }

            var conflicted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sub in _manifest.Subroutines)
            {
                if (_funcIds.ContainsKey(sub.Name))
                {
                    Error(ProjectIssueCodes.SubroutineExists, $"Podprogram '{sub.Name}' już istnieje w projekcie.", $"subroutines, '{sub.Name}'");
                    conflicted.Add(sub.Name);
                }
            }

            // [INTENCJA I POWÓD DZIAŁANIA]
            // Numery FuncID nowych podprogramów są przydzielane z góry, bo podprogramy mogą wywoływać się nawzajem.
            if (_options.CanCreateFunctions)
            {
                foreach (var sub in _manifest.Subroutines.Where(s => !conflicted.Contains(s.Name)))
                {
                    _funcIds[sub.Name] = _nextFunc++;
                }
            }

            foreach (var sub in _manifest.Subroutines.Where(s => !conflicted.Contains(s.Name)))
            {
                var extras = _manifest.Append.Where(a => string.Equals(a.Subroutine, sub.Name, StringComparison.OrdinalIgnoreCase)).Select(a => a.Spec).ToList();
                var merged = Merge(sub, extras);
                var place = $"podprogram '{sub.Name}'";
                CheckBindings(merged, place);
                CheckCalls(merged, place);
                CheckWrites(merged, place);

                try
                {
                    if (_options.CanCreateFunctions)
                    {
                        var funcId = _funcIds[sub.Name];
                        var strips = BuildStrips(merged, funcId, includeReturn: true, firstSequence: 1);
                        TouchCall(funcId, sub.Name);
                        _functions.Add(new PlannedFunction(funcId, sub.Name, true, _nextGuid++, _nextGuid++, strips));
                    }
                    else
                    {
                        _exports.Add(VlxLayoutPlanner.Plan(merged));
                        Info(
                            ProjectIssueCodes.SubroutineExported,
                            $"Podprogram '{sub.Name}' trafi do osobnego pliku .vlx (zapis funkcji do .vlp wymaga podpisu COM).",
                            place);
                    }
                }
                catch (InvalidDataException ex)
                {
                    Error(ToolIssueCodes.InputInvalid, ex.Message, place);
                }
            }
        }

        private void PlanAppends()
        {
            var order = new List<(int FuncId, string Name)>();
            var strips = new Dictionary<int, List<PlannedProjectStrip>>();

            foreach (var append in _manifest.Append)
            {
                if (_newNames.Contains(append.Subroutine))
                {
                    continue;
                }

                var place = $"append, podprogram '{append.Subroutine}'";
                if (!_snapshot.Functions.Any(f => string.Equals(f.Name, append.Subroutine, StringComparison.OrdinalIgnoreCase)))
                {
                    Error(ToolIssueCodes.InputInvalid, $"Podprogram '{append.Subroutine}' nie istnieje w projekcie ani w sekcji subroutines.", place);
                    continue;
                }

                var funcId = _funcIds[append.Subroutine];
                var kept = new List<VlxRungSpec>();
                for (var r = 0; r < append.Spec.Rungs.Count; r++)
                {
                    var rung = append.Spec.Rungs[r];
                    if (!_options.CanCreateFunctions && CallsOf(rung).Any(_newNames.Contains))
                    {
                        Warning(
                            ProjectIssueCodes.RungSkipped,
                            "Rung wywołuje nowy podprogram zapisany poza .vlp; pominięto go (dopisz ręcznie po imporcie .vlx).",
                            $"{place}, rung {r + 1}");
                        _skipped.Add($"{append.Subroutine}: rung {r + 1}");
                        continue;
                    }

                    kept.Add(rung);
                }

                if (kept.Count == 0)
                {
                    continue;
                }

                var spec = append.Spec with { Rungs = kept };
                CheckBindings(spec, place);
                CheckCalls(spec, place);
                CheckWrites(spec, place);

                try
                {
                    _appendCounters.TryGetValue(funcId, out var used);
                    var built = BuildStrips(spec, funcId, includeReturn: false, firstSequence: AppendSequenceBase + used + 1);
                    _appendCounters[funcId] = used + built.Count;
                    _rungsAppended += built.Count;
                    if (!strips.TryGetValue(funcId, out var list))
                    {
                        list = [];
                        strips[funcId] = list;
                        order.Add((funcId, append.Subroutine));
                    }

                    list.AddRange(built);
                }
                catch (InvalidDataException ex)
                {
                    Error(ToolIssueCodes.InputInvalid, ex.Message, place);
                }
            }

            foreach (var (funcId, name) in order)
            {
                _functions.Add(new PlannedFunction(funcId, name, false, 0, 0, strips[funcId], PlanEmptyRungRemoval(funcId)));
            }
        }

        // [INTENCJA I POWÓD DZIAŁANIA]
        // VisiLogic zakłada w pustym projekcie (! Main Routine) puste szczeble; szczeble dopisane sekcją append lądowałyby za nimi.
        // W trybie szablonu usuwamy je, gdy funkcja jest procedurą główną (2) albo podprogramem (3), szczebel nie jest Return Strip,
        // nie ma elementów, komentarza ani etykiety.
        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Funkcji objętej sekcją ladder nie ruszamy, bo numery szczebli w ladder są względne wobec pliku źródłowego.
        // _Start (typ 1) jest pomijany bez wyjątków. Writer i tak sprawdza w transakcji, że szczebel jest pusty.
        private List<int>? PlanEmptyRungRemoval(int funcId)
        {
            if (!_options.IsTemplateMode)
            {
                return null;
            }

            var function = _snapshot.Functions.FirstOrDefault(f => f.FuncId == funcId);
            if (function is null || function.FunctionType is not (2 or 3))
            {
                return null;
            }

            if (_manifest.Ladder.Any(l => string.Equals(l.Subroutine, function.Name, StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            var removed = _snapshot.Strips
                .Where(s => s.FuncId == funcId && !s.IsReturn && IsBlankText(s.Comment) && IsBlankText(s.Label) && !ElementsByStrip[s.StripId].Any())
                .OrderBy(s => s.SeqNum)
                .Select(s => s.StripId)
                .ToList();
            if (removed.Count == 0)
            {
                return null;
            }

            Info(
                ProjectIssueCodes.EmptyRungsRemoved,
                $"Usunięto {removed.Count} pustych szczebli szablonu z '{function.Name}'.",
                $"append, podprogram '{function.Name}'");
            return removed;
        }

        private static bool IsBlankText(string text) => string.IsNullOrWhiteSpace(text.Replace("\0", string.Empty, StringComparison.Ordinal));

        // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
        // Geometrię liczy VlxLayoutPlanner (numeracja od 1); tutaj każdy pasek, element i zbocze dostaje identyfikator
        // z puli projektu (MAX+1...). Wywołanie (31, 32000) wskazuje po nazwie FuncID, a stałe (37, indeks) są
        // deduplikowane po wartości także względem stałych istniejących w projekcie.
        private List<PlannedProjectStrip> BuildStrips(VlxSubroutineSpec spec, int funcId, bool includeReturn, int firstSequence)
        {
            var plan = VlxLayoutPlanner.Plan(spec);
            var constantValues = plan.Operands
                .Where(o => o.TypeCode == VlxOperandTypes.Constant)
                .ToDictionary(o => o.Address, o => o.PowerUp);

            foreach (var operand in plan.Operands)
            {
                if (operand.TypeCode is VlxOperandTypes.Constant or VlxOperandTypes.SubroutineCall)
                {
                    continue;
                }

                var isTimer = operand.TypeCode == 11;
                Touch(
                    operand.TypeCode,
                    operand.Address,
                    string.IsNullOrEmpty(operand.Description) ? null : operand.Description,
                    isTimer && operand.PowerUp != 0m ? operand.PowerUp : null);
            }

            var result = new List<PlannedProjectStrip>();
            foreach (var strip in plan.Strips)
            {
                if (strip.IsReturn && !includeReturn)
                {
                    continue;
                }

                var stripId = _nextStrip++;
                var elements = new List<PlannedElement>(strip.Elements.Count);
                var riseFalls = new List<PlannedRiseFall>();

                foreach (var element in strip.Elements)
                {
                    var elementId = _nextElement++;
                    var bindings = new List<PlannedBinding>(element.Bindings.Count);
                    foreach (var binding in element.Bindings)
                    {
                        if (binding.TypeCode == VlxOperandTypes.Constant)
                        {
                            bindings.Add(binding with { Address = GetConstant(constantValues[binding.Address]) });
                        }
                        else if (binding.TypeCode == VlxOperandTypes.SubroutineCall)
                        {
                            var target = element.MoreParamsText;
                            var targetId = _funcIds.TryGetValue(target, out var known) ? known : 0;
                            if (targetId != 0 || _funcIds.ContainsKey(target))
                            {
                                TouchCall(targetId, target);
                            }

                            bindings.Add(binding with { Address = targetId });
                        }
                        else
                        {
                            bindings.Add(binding);
                        }
                    }

                    var moreParams = element.ElementType == (int)VlxOpcode.CallSub ? string.Empty : element.MoreParamsText;
                    elements.Add(new PlannedElement(elementId, stripId, element.ElementType, element.Xs, element.Ys, element.Dx, element.Dy, moreParams, bindings, element.Flow));
                }

                // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
                // Indeks RiseFallTbl numeruje styki zboczowe rzędami (Ys, potem Xs), nie kolejnością tworzenia elementów:
                // przy gałęziach równoległych te dwie kolejności się różnią. Dla rungu jednorzędowego wynik jest taki sam jak wcześniej.
                var riseIndex = 0;
                foreach (var edge in elements
                    .Where(e => e.ElementType is (int)VlxOpcode.ContactRising or (int)VlxOpcode.ContactFalling)
                    .OrderBy(e => e.Ys)
                    .ThenBy(e => e.Xs))
                {
                    riseFalls.Add(new PlannedRiseFall(_nextRiseFall++, edge.ElementId, stripId, riseIndex++));
                }

                result.Add(new PlannedProjectStrip(
                    stripId, funcId, firstSequence + strip.SequenceNumber - 1, strip.Comment, strip.IsReturn, strip.Height, elements, riseFalls));
            }

            return result;
        }

        private void PlanDisplays()
        {
            var displays = _manifest.Displays;
            if (displays is null || displays.Specs.Count == 0)
            {
                return;
            }

            // [OSTRZEŻENIA I KONSEKWENCJE]
            // Baza projektu nie przechowuje rozdzielczości, więc zgodność ekranów z panelem sprawdza się po modelu jednostki.
            // Ekrany większe niż panel byłyby obcięte na sterowniku, dlatego plan ekranów jest wtedy przerywany.
            var panel = HmiScreen.ForModel(_options.PanelModel);
            if (panel is not { } panelScreen)
            {
                Warning(
                    ProjectIssueCodes.PanelScreenNotChecked,
                    $"Model sterownika '{_options.PanelModel ?? "nieznany"}' nie ma znanej rozdzielczości panelu; ekrany sprawdzone tylko względem {displays.Screen}.",
                    "displays");
            }
            else if (displays.Screen.Width > panelScreen.Width || displays.Screen.Height > panelScreen.Height)
            {
                Error(
                    ProjectIssueCodes.PanelScreenMismatch,
                    $"Ekrany przygotowane dla {displays.Screen}, a panel modelu '{_options.PanelModel}' ma {panelScreen}; zmień pole 'screen' i układ elementów.",
                    "displays");
                return;
            }
            else if (displays.Screen != panelScreen)
            {
                Warning(
                    ProjectIssueCodes.PanelScreenNotChecked,
                    $"Ekrany przygotowane dla {displays.Screen} na panelu {panelScreen} (model '{_options.PanelModel}'); zajmą lewy górny róg ekranu. Ustaw 'screen': \"{panelScreen}\" i rozmieść elementy na całym panelu.",
                    "displays");
            }

            var specs = displays.Specs;
            if (!_options.IsTemplateMode && specs.Any(s => s.IsStartUp))
            {
                Error(
                    ProjectIssueCodes.StartupInBase,
                    "Ekran startowy nie może być dodany do istniejącego projektu (zmieniłby kolejność ekranów); usuń 'startup' albo użyj --template.",
                    "displays");
            }

            var (takeover, takeoverIndex) = FindStartupTakeover(specs);

            // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
            // Nazwa przejmowanej strony startowej zostaje zastąpiona nazwą ekranu z manifestu, więc nie liczy się jako zajęta (PRJ023).
            var existingNames = new HashSet<string>(
                _snapshot.Pages.Where(p => takeover is null || p.Id != takeover.Id).Select(p => p.Description),
                StringComparer.OrdinalIgnoreCase);

            // [WYJAŚNIENIE ALGORYTMU I ZAAWANSOWANEJ MATEMATYKI]
            // Przejęta strona przerywa ciągłość numeracji (Id 1, potem MAX+1...), więc skoki mapują indeks ekranu z manifestu
            // na Id strony przez tę listę, a nie przez arytmetykę firstPageId + n - 1.
            var pageIds = new List<int>(specs.Count);
            for (var d = 0; d < specs.Count; d++)
            {
                pageIds.Add(takeover is not null && d == takeoverIndex ? takeover.Id : _nextPage++);
            }

            for (var d = 0; d < specs.Count; d++)
            {
                var spec = specs[d];
                var place = $"displays, ekran {d + 1}";
                if (existingNames.Contains(spec.Name))
                {
                    Error(ProjectIssueCodes.PageNameExists, $"Ekran '{spec.Name}' już istnieje w projekcie.", place);
                }

                var pageId = pageIds[d];
                if (takeover is not null && d == takeoverIndex)
                {
                    _displays.Add(new PlannedDisplay(pageId, spec.Name, true, 1, HmiColors.DefaultPageBackground, takeover.Guid, ReplacesExisting: true));
                }
                else
                {
                    _displays.Add(new PlannedDisplay(pageId, spec.Name, false, 2, HmiColors.DefaultPageBackground, _nextGuid++));
                }

                Touch(30, pageId, spec.Name, null, 5, 0);

                for (var e = 0; e < spec.Elements.Count; e++)
                {
                    var elementPlace = $"{place}, element {e + 1}";
                    var element = spec.Elements[e];
                    if (element.VarType == HmiCodes.VarTrend)
                    {
                        element = PrepareTrendElement(element, TrendNameOf(displays, d, e), elementPlace);
                    }

                    var planned = new PlannedHmiElement(_nextHmiElement++, pageId, _nextGuid++, e + 1, element);
                    _elements.Add(planned);
                    foreach (var link in element.Operands)
                    {
                        if (link.Purpose == 2 && link.Type != HmiCodes.OperandMb)
                        {
                            Error(ProjectIssueCodes.TouchNotMb, "Operand dotyku nie jest bitem MB; dotyk działa tylko na MB.", elementPlace);
                        }
                        else if (link.Purpose == 2)
                        {
                            WarnTouchWrittenByLad(link.Address, elementPlace);
                        }

                        if (VlxOperandTypes.IsKnownCode(link.Type))
                        {
                            Touch(link.Type, link.Address, null, null);
                        }

                        _hmiOperands.Add(new PlannedHmiOperand(planned.Id, link.Type, link.Address, link.Purpose));
                    }
                }

                for (var j = 0; j < spec.Jumps.Count; j++)
                {
                    var jump = spec.Jumps[j];
                    Touch(HmiCodes.OperandMb, jump.TouchAddress, null, null);
                    if (jump.TargetDisplayId < 1 || jump.TargetDisplayId > pageIds.Count)
                    {
                        Error(ToolIssueCodes.InputInvalid, $"Skok do nieistniejącego ekranu {jump.TargetDisplayId} (dostępne 1..{pageIds.Count}).", $"{place}, skok {j + 1}");
                        continue;
                    }

                    _jumps.Add(new PlannedJump(pageId, j + 1, HmiCodes.OperandMb, jump.TouchAddress, HmiCodes.JumpDisplayType, pageIds[jump.TargetDisplayId - 1]));
                }
            }
        }

        // [INTENCJA I POWÓD DZIAŁANIA]
        // Tryb szablonu: ekran ze startup przejmuje pustą stronę startową (najmniejszy Id w module 1), bo inaczej HMI startowałoby
        // na pustym ekranie szablonu. Tryb base zgłasza PRJ032 wyżej i nie przejmuje niczego.
        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Kilka ekranów startowych: PRJ033. Strona startowa z elementami: PRJ034. Brak strony startowej w snapshocie:
        // ekran powstaje jako nowa strona, bez błędu.
        private (SnapshotPage? Page, int Index) FindStartupTakeover(IReadOnlyList<HmiDisplaySpec> specs)
        {
            if (!_options.IsTemplateMode)
            {
                return (null, -1);
            }

            var startups = Enumerable.Range(0, specs.Count).Where(i => specs[i].IsStartUp).ToList();
            if (startups.Count > 1)
            {
                Error(ProjectIssueCodes.MultipleStartup, $"Tylko jeden ekran może mieć 'startup' (znaleziono {startups.Count}).", "displays");
                return (null, -1);
            }

            var page = _snapshot.StartupPage;
            if (startups.Count == 0 || page is null)
            {
                return (null, -1);
            }

            if (page.ElementCount > 0)
            {
                Error(
                    ProjectIssueCodes.StartupNotEmpty,
                    $"Ekran startowy szablonu '{page.Description}' nie jest pusty ({page.ElementCount} elementów); użyj pustego projektu albo usuń 'startup'.",
                    $"displays, ekran {startups[0] + 1}");
                return (null, -1);
            }

            return (page, startups[0]);
        }

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Dotyk HMI ustawia bit MB; jeśli LAD (projekt lub nowe szczeble) też go zapisuje, przycisk może nadpisać logikę.
        // Wzorzec „HMI ustawia, LAD kasuje cewką R” jest poprawny, dlatego to ostrzeżenie, raz na adres.
        private void WarnTouchWrittenByLad(int address, string place)
        {
            var key = (HmiCodes.OperandMb, address);
            if (_written.Contains(key) && _touchWarned.Add(address))
            {
                Warning(
                    ProjectIssueCodes.TouchWrittenByLad,
                    $"Bit MB {address} ustawiany dotykiem HMI jest też zapisywany w LAD; zamierzone tylko, gdy LAD kasuje go po obsłużeniu.",
                    place);
            }
        }

        private static string? TrendNameOf(ResolvedDisplays displays, int display, int element) =>
            display < displays.TrendNames.Count && element < displays.TrendNames[display].Count ? displays.TrendNames[display][element] : null;

        private HmiElementSpec PrepareTrendElement(HmiElementSpec element, string? name, string place)
        {
            if (string.IsNullOrEmpty(name))
            {
                Error(ProjectIssueCodes.TrendReference, "Element typu trend nie ma pola 'trend' z nazwą trendu z sekcji trends.", place);
                return element;
            }

            var index = _manifest.Trends.ToList().FindIndex(t => string.Equals(t.Name, name, StringComparison.Ordinal));
            if (index < 0)
            {
                Error(ProjectIssueCodes.TrendReference, $"Element odwołuje się do nieznanego trendu '{name}'.", place);
                return element;
            }

            if (element.Dx < 200 || element.Dy < 140)
            {
                Error(ProjectIssueCodes.TrendTooSmall, $"Element trendu ma {element.Dx}x{element.Dy} px; minimum to 200x140.", place);
            }

            var trend = _manifest.Trends[index];
            if (trend.Curves.Count > MaxBagCurves)
            {
                Error(
                    ProjectIssueCodes.TrendBagTemplate,
                    $"Trend '{name}' ma {trend.Curves.Count} krzywych; element ekranu obsługuje najwyżej {MaxBagCurves}.",
                    place);
                return element;
            }

            var trendId = _snapshot.MaxTrendId + index + 1;
            var ints = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["trendid"] = trendId,
                ["listcount"] = trend.Curves.Count,
            };
            var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // [INTENCJA I POWÓD DZIAŁANIA]
            // Nazwy kluczy jak w property bag VisiLogic: sufiks krzywej po podkreśleniu (color_1, curveid_1, name_1).
            for (var n = 1; n <= trend.Curves.Count; n++)
            {
                ints[$"color_{n}"] = trend.Curves[n - 1].Color;
                ints[$"curveid_{n}"] = ((trendId - 1) * 8) + n;
                texts[$"name_{n}"] = trend.Curves[n - 1].Name;
            }

            ValidateBagKeys(ints.Keys.Concat(texts.Keys), place);
            return element with { Bag = HmiBagKind.Trend, BagInts = ints, BagTexts = texts };
        }

        // [OBSŁUGA BŁĘDÓW, ANOMALII I PRZYPADKÓW BRZEGOWYCH (EDGE CASES)]
        // Szablon trendu jest binarny i zależny od wersji VisiLogic; brak klucza w szablonie zgłaszamy w planie (PRJ027),
        // zamiast przerywać dopiero w trakcie zapisu bazy.
        private void ValidateBagKeys(IEnumerable<string> keys, string place)
        {
            if (_options.TrendBagTemplate is null || _bagTemplateReported)
            {
                return;
            }

            try
            {
                var present = new HashSet<string>(HmiPropertyBag.Parse(_options.TrendBagTemplate).Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
                var missing = keys.Where(k => !present.Contains(k)).ToArray();
                if (missing.Length > 0)
                {
                    _bagTemplateReported = true;
                    Error(ProjectIssueCodes.TrendBagTemplate, $"Szablon trendu nie zawiera kluczy: {string.Join(", ", missing)}.", place);
                }
            }
            catch (InvalidDataException ex)
            {
                _bagTemplateReported = true;
                Error(ProjectIssueCodes.TrendBagTemplate, $"Szablon trendu jest uszkodzony: {ex.Message}", place);
            }
        }

        private void PlanTrends()
        {
            if (_manifest.Trends.Count == 0)
            {
                return;
            }

            var names = new HashSet<string>(_snapshot.Trends.Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
            long total = _snapshot.Trends.Sum(t => (long)t.HistoryPoints * t.CurveCount);

            for (var i = 0; i < _manifest.Trends.Count; i++)
            {
                var trend = _manifest.Trends[i];
                var place = $"trends, '{trend.Name}'";
                if (!names.Add(trend.Name))
                {
                    Error(ProjectIssueCodes.TrendNameExists, $"Trend '{trend.Name}' już istnieje w projekcie albo w manifeście.", place);
                }

                var trendId = _snapshot.MaxTrendId + i + 1;
                var curves = new List<PlannedCurve>();
                for (var n = 1; n <= trend.Curves.Count; n++)
                {
                    var curve = trend.Curves[n - 1];
                    curves.Add(new PlannedCurve(((trendId - 1) * 8) + n, curve.OperandAddress, curve.Min, curve.Max, curve.Name, curve.Color));
                    Touch(HmiCodes.OperandMi, curve.OperandAddress, null, null);
                }

                Touch(HmiCodes.OperandMb, trend.EraseHistoryAddress, null, null);
                var descriptionType = 0;
                var descriptionAddress = 0;
                if (trend.DescriptionAddress is { } description)
                {
                    Touch(HmiCodes.OperandMi, description, null, null);
                    descriptionType = HmiCodes.OperandMi;
                    descriptionAddress = description;
                }

                if (trend.UsesLegacyRunKey)
                {
                    Warning(ProjectIssueCodes.TrendLegacyRunKey, "Pole 'run' trendu jest przestarzałe; użyj 'eraseHistory' (bit MB kasowania historii).", place);
                }

                total += (long)trend.HistoryPoints * trend.Curves.Count;
                _trends.Add(new PlannedTrend(
                    trendId,
                    trend.Name,
                    trend.SamplingInterval,
                    trend.HistoryPoints,
                    trend.EraseHistoryAddress,
                    curves,
                    descriptionType,
                    descriptionAddress));
            }

            if (total > _manifest.TrendHistoryLimit)
            {
                Error(
                    ProjectIssueCodes.TrendHistoryLimit,
                    $"Suma punktów historii trendów ({total}) przekracza limit {_manifest.TrendHistoryLimit}; zmniejsz 'historyPoints' albo liczbę krzywych.",
                    "trends");
            }
        }

        private void CheckIdRanges()
        {
            var checks = new (string Name, int Value)[]
            {
                ("StripID", _nextStrip - 1),
                ("ElmntID", _nextElement - 1),
                ("RiseFallID", _nextRiseFall - 1),
                ("FuncID", _nextFunc - 1),
                ("Pages.Id", _nextPage - 1),
                ("HMI_Elements.ID", _nextHmiElement - 1),
            };

            foreach (var (name, value) in checks)
            {
                if (value > MaxId)
                {
                    Error(ProjectIssueCodes.IdRangeExceeded, $"Identyfikator {name} przekroczył {MaxId} (wartość {value}).");
                }
            }
        }
    }
}
