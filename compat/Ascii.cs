namespace System.Text;

/// <summary>The part of the .NET 10 class that this program uses.</summary>
[Microsoft.CodeAnalysis.Embedded]
internal static class Ascii
{
    /// <summary>Whether the text has only ASCII characters; empty text and null count as valid.</summary>
    public static bool IsValid(string? value) => value is null || value.All(character => character < 128);
}
