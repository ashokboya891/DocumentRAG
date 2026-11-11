using System.Security.Cryptography;
using DocumentRAG.Services.Interfaces;

namespace DocumentRAG.Services;

public class DocumentHashService : IDocumentHashService
{
    public async Task<string> CalculateHashAsync(Stream fileStream)
    {
        using var sha256 = SHA256.Create();

        var hashBytes = await sha256.ComputeHashAsync(fileStream);

        return Convert.ToHexString(hashBytes);
    }
}