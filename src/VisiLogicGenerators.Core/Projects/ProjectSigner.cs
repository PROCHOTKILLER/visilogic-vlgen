using System.Data.OleDb;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;
using VisiLogicGenerators.Core.Database;
using VisiLogicGenerators.Core.Localization;
using VisiLogicGenerators.Core.Resources;

namespace VisiLogicGenerators.Core.Projects;

/// <summary>Computation of the checksum of the <c>LdrFunctions</c> table (the CRC used in the project signature).</summary>
public interface IFunctionTableCrc
{
    /// <summary>Computes the CRC of the function table of the database <paramref name="databasePath"/> (the provider password is passed by the caller).</summary>
    long Compute(string databasePath, string password);
}

/// <summary>Implementation through the COM object <c>UnUtGlb1.clsMD5</c> from the VisiLogic installation (x86 process only).</summary>
public sealed class ComFunctionTableCrc : IFunctionTableCrc
{
    public const string ProgId = "UnUtGlb1.clsMD5";

    // [WARNINGS AND CONSEQUENCES]
    // The VisiLogic COM library is 32-bit and requires VisiLogic on the machine; without COM the signature is not available.
    public static bool IsAvailable => !Environment.Is64BitProcess && Type.GetTypeFromProgID(ProgId) is not null;

    public long Compute(string databasePath, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        ArgumentNullException.ThrowIfNull(password);

        var md5Type = Type.GetTypeFromProgID(ProgId)
            ?? throw new PlatformNotSupportedException(Msg.Format(ProjectText.Signer_MissingComLibrary, ProgId));
        var connectionType = Type.GetTypeFromProgID("ADODB.Connection")
            ?? throw new PlatformNotSupportedException(Msg.Format(ProjectText.Signer_MissingAdodb, "ADODB.Connection"));
        var recordsetType = Type.GetTypeFromProgID("ADODB.Recordset")
            ?? throw new PlatformNotSupportedException(Msg.Format(ProjectText.Signer_MissingAdodb, "ADODB.Recordset"));

        object? md5 = null;
        object? connection = null;
        object? recordset = null;
        try
        {
            md5 = Activator.CreateInstance(md5Type);
            connection = Activator.CreateInstance(connectionType);
            recordset = Activator.CreateInstance(recordsetType);

            // [INTENT AND RATIONALE]
            // ADODB requires its own connection (Jet 4.0 + provider password); the Recordset is static (CursorLocation 3),
            // and the CRC is computed by the VisiLogic library over the set of rows sorted by FuncID.
            dynamic dynamicConnection = connection!;
            dynamicConnection.Open($"Provider=Microsoft.Jet.OLEDB.4.0;Data Source={databasePath};Jet OLEDB:Database Password={password};Mode=Read");

            dynamic dynamicRecordset = recordset!;
            dynamicRecordset.CursorLocation = 3;
            dynamicRecordset.Open("SELECT * FROM LdrFunctions ORDER by FuncID", dynamicConnection, 3, 1);

            dynamic dynamicMd5 = md5!;
            object result = dynamicMd5.GenerateCrcFromResulSetData(dynamicRecordset, true);
            return Convert.ToInt64(result, CultureInfo.InvariantCulture);
        }
        catch (COMException ex)
        {
            throw new InvalidDataException(Msg.Format(ProjectText.Signer_CrcComError, ex.HResult), ex);
        }
        catch (RuntimeBinderException ex)
        {
            throw new InvalidDataException(ProjectText.Signer_UnexpectedInterface, ex);
        }
        finally
        {
            CloseQuietly(recordset);
            CloseQuietly(connection);
            Release(recordset);
            Release(connection);
            Release(md5);
        }
    }

    private static void CloseQuietly(object? comObject)
    {
        if (comObject is null)
        {
            return;
        }

        try
        {
            dynamic dynamicObject = comObject;
            dynamicObject.Close();
        }
        catch (COMException)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // Closing is best-effort: a COM error during cleanup must not hide the result or the original error.
        }
        catch (RuntimeBinderException)
        {
            // [ERROR HANDLING AND EDGE CASES]
            // An object without a Close method (not opened) is skipped.
        }
    }

    private static void Release(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            Marshal.FinalReleaseComObject(comObject);
        }
    }
}

/// <summary>Result of signing: whether the signature was written and which <c>VscrlPos</c> value had to be set for the new function.</summary>
public sealed record SignResult(bool Signed, int VscrlPos);

/// <summary>ProjectTable fields needed for the signature: the timestamp (ID 121) and the signature (ID 58); the values do not reach the logs.</summary>
public sealed record SignatureFields(string? Pt121, string? Pt58)
{
    public override string ToString() => nameof(SignatureFields);

    /// <summary>Reads both fields from the project database (read-only connection).</summary>
    public static SignatureFields Read(VisiLogicDatabaseOptions database, string databasePath)
    {
        ArgumentNullException.ThrowIfNull(database);
        try
        {
            using var connection = database.OpenConnection(databasePath, readOnly: true);
            using var command = new OleDbCommand("SELECT ID, StringField FROM ProjectTable WHERE ID IN (58, 121)", connection);
            using var reader = command.ExecuteReader();
            string? pt58 = null;
            string? pt121 = null;
            while (reader.Read())
            {
                var value = reader.IsDBNull(1) ? null : Convert.ToString(reader.GetValue(1), CultureInfo.InvariantCulture);
                switch (Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture))
                {
                    case 58:
                        pt58 = value;
                        break;
                    case 121:
                        pt121 = value;
                        break;
                }
            }

            return new SignatureFields(pt121, pt58);
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
        }
    }
}

/// <summary>Project signature (ProjectTable 58) after adding functions: pure arithmetic and writing to the database.</summary>
public sealed class ProjectSigner(VisiLogicDatabaseOptions database, IFunctionTableCrc crc)
{
    public const int MaxVscrlPos = 200;

    // [ALGORITHM AND MATH]
    // The new signature is the whole ProjectSignature formula for an unchanged PT121 and the new CRC. Conditions:
    // 1) the formula with the reference CRC reproduces the current signature character for character (otherwise the source is unsigned or the formula does not match);
    // 2) the sum of the middle part fits in 10 digits (a negative CRC is allowed, VisiLogic writes it itself);
    // 3) the length of the signature does not change. Condition 2 can be satisfied with a salt in VscrlPos, condition 1 cannot.
    public static bool TryComputeSignature(string? pt121, string? pt58Reference, long crcReference, long crcNew, out string? signature)
    {
        signature = null;
        if (!ReferenceMatches(pt121, pt58Reference, crcReference))
        {
            return false;
        }

        if (!ProjectSignature.TryBuild(pt121, crcNew, out var next) || next.Length != pt58Reference!.Length)
        {
            return false;
        }

        signature = next;
        return true;
    }

    /// <summary>Whether the formula with the reference CRC reproduces the current signature (condition for safely rewriting the signature).</summary>
    public static bool ReferenceMatches(string? pt121, string? pt58Reference, long crcReference) =>
        !string.IsNullOrEmpty(pt58Reference)
        && ProjectSignature.TryBuild(pt121, crcReference, out var reference)
        && string.Equals(reference, pt58Reference, StringComparison.Ordinal);

    public long ComputeCrc(string databasePath) => crc.Compute(databasePath, database.EffectivePassword);

    // [ERROR HANDLING AND EDGE CASES]
    // When the signature of the source copy does not match the formula, we stop without writing: overwriting it would give a file
    // that VisiLogic does not open (Error 20101025). When the sum of the middle part with the new CRC exceeds 10 digits, we change
    // VscrlPos of the new function (0..200; a cosmetic scroll position field) and compute the CRC again. After writing, the signature
    // is read back and checked once more.
    /// <summary>Signs the project after new functions are written; <paramref name="crcReference"/> is the CRC of the unchanged copy.</summary>
    public SignResult Sign(string databasePath, long crcReference, int newFuncId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        var fields = SignatureFields.Read(database, databasePath);
        if (!ReferenceMatches(fields.Pt121, fields.Pt58, crcReference))
        {
            throw new InvalidDataException(ProjectText.Signer_SourceSignatureMismatch);
        }

        for (var position = 0; position <= MaxVscrlPos; position++)
        {
            if (position > 0)
            {
                SetVscrlPos(databasePath, newFuncId, position);
            }

            var crcNew = ComputeCrc(databasePath);
            if (TryComputeSignature(fields.Pt121, fields.Pt58, crcReference, crcNew, out var signature))
            {
                WritePt58(databasePath, signature!);
                var written = SignatureFields.Read(database, databasePath);
                if (ProjectSignature.Check(written.Pt121, written.Pt58, ComputeCrc(databasePath)) != ProjectSignatureState.Verified)
                {
                    throw new InvalidDataException(ProjectText.Signer_VerificationFailed);
                }

                return new SignResult(true, position);
            }
        }

        throw new InvalidDataException(ProjectText.Signer_NoValidSignature);
    }

    private void WritePt58(string databasePath, string value)
    {
        try
        {
            using var connection = database.OpenConnection(databasePath, readOnly: false);
            using var command = new OleDbCommand("UPDATE ProjectTable SET StringField = ? WHERE ID = 58", connection);
            command.Parameters.Add(new OleDbParameter { OleDbType = OleDbType.VarWChar, Value = value });
            if (command.ExecuteNonQuery() != 1)
            {
                throw new InvalidDataException(ProjectText.Signer_UpdateFailed);
            }
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
        }
    }

    private void SetVscrlPos(string databasePath, int funcId, int position)
    {
        try
        {
            using var connection = database.OpenConnection(databasePath, readOnly: false);
            using var command = new OleDbCommand("UPDATE LdrFunctions SET VscrlPos = ? WHERE FuncID = ?", connection);
            command.Parameters.Add(new OleDbParameter { OleDbType = OleDbType.Integer, Value = position });
            command.Parameters.Add(new OleDbParameter { OleDbType = OleDbType.Integer, Value = funcId });
            command.ExecuteNonQuery();
        }
        finally
        {
            OleDbConnection.ReleaseObjectPool();
        }
    }
}
