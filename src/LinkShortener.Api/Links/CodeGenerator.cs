using System.Security.Cryptography;

namespace LinkShortener.Api.Links;

public static class CodeGenerator
{
    private const string Alphabet = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no look-alikes (0/O, 1/l/I)

    public static string Create(int length = 7) => RandomNumberGenerator.GetString(Alphabet, length);
}
