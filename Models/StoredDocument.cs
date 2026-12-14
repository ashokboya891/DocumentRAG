namespace DocumentRAG.Models;

/// <summary>One uploaded document, as the admin page lists it.</summary>
public record StoredDocument(Guid DocumentId, string FileName, int Chunks);
