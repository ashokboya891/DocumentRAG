namespace DocumentRAG.Models.Options;

public class QdrantOptions
{
    public const string SectionName = "Qdrant";

    public string BaseUrl { get; set; } = "http://localhost:6333/";

    public string CollectionName { get; set; } = "documents";

    public int TimeoutSeconds { get; set; } = 60;
}

public class CrossEncoderOptions
{
    public const string SectionName = "CrossEncoder";

    public string BaseUrl { get; set; } = "http://127.0.0.1:8000/";

    public int TimeoutSeconds { get; set; } = 30;
}
