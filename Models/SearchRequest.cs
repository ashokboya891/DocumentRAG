namespace DocumentRAG.Models
{
    public class SearchRequest
    {
        public string Question { get; set; } = string.Empty;

        public Guid? DocumentId { get; set; }

    }
}
