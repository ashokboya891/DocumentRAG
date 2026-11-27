using DocumentRAG.Models;
using DocumentRAG.Models.Options;
using DocumentRAG.Services;
using Microsoft.Extensions.Options;

namespace DocumentRAG.Tests.Unit;

public class HybridFusionTests
{
    private static readonly Guid Doc = Guid.NewGuid();

    private static RetrievedChunk Chunk(int index) => new() { DocumentId = Doc, ChunkIndex = index, Text = $"chunk {index}" };

    private static HybridSearchService Service(double vectorWeight = 1.0, double keywordWeight = 0.7) =>
        new(Options.Create(new RagOptions { Rrf = new RrfOptions { K = 60, VectorWeight = vectorWeight, KeywordWeight = keywordWeight } }));

    [Fact]
    public void ChunkFoundByBothRetrievers_RanksFirst()
    {
        var vector = new List<RetrievedChunk> { Chunk(1), Chunk(2) };
        var keyword = new List<RetrievedChunk> { Chunk(3), Chunk(2) };

        var fused = Service().Fuse([(vector, 1.0), (keyword, 0.7)], 3);

        Assert.Equal(2, fused[0].ChunkIndex);
        Assert.Equal(3, fused.Count);
    }

    [Fact]
    public void Weights_DecideBetweenTwoTopHits()
    {
        var vector = new List<RetrievedChunk> { Chunk(1) };
        var keyword = new List<RetrievedChunk> { Chunk(2) };

        var fused = Service().Fuse([(vector, 1.0), (keyword, 0.7)], 2);

        Assert.Equal(1, fused[0].ChunkIndex); // vector weight is higher
    }

    [Fact]
    public void MultiQueryLists_AccumulateEvidence()
    {
        // Chunk 5 is never first but appears in every variant's list.
        var lists = Enumerable.Range(0, 4)
            .Select(i => (new List<RetrievedChunk> { Chunk(10 + i), Chunk(5) }, 1.0))
            .ToList();

        var fused = Service().Fuse(lists, 3);

        Assert.Equal(5, fused[0].ChunkIndex);
    }

    [Fact]
    public void TopK_LimitsResults()
    {
        var vector = Enumerable.Range(0, 10).Select(Chunk).ToList();

        Assert.Equal(4, Service().Fuse([(vector, 1.0)], 4).Count);
    }
}
