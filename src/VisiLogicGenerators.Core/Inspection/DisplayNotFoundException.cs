namespace VisiLogicGenerators.Core.Inspection;

/// <summary>
/// The screen given in <c>--display</c> does not exist in the project (INS007); the CLI turns it into a usage error (exit code 1).
/// </summary>
public sealed class DisplayNotFoundException(string message) : Exception(message);
