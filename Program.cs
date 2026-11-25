
using System.Reflection;
using DocumentRAG.Services;
using DocumentRAG.Services.Interfaces;

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddControllers();

    builder.Services.AddScoped<IRerankingService, RerankingService>();

    builder.Services.AddHttpClient<ICrossEncoderService, CrossEncoderService>(
    client =>
    {
        var baseUrl = builder.Configuration["CrossEncoder:BaseUrl"]
            ?? "http://127.0.0.1:8000/";

        client.BaseAddress = new Uri(baseUrl);
        client.Timeout = TimeSpan.FromMinutes(2);
    });


    builder.Services.AddScoped<IHybridSearchService, HybridSearchService>();

    builder.Services.AddScoped<IQueryRewritingService,QueryRewritingService>();

    // Register evaluation service
    builder.Services.AddScoped<IEvaluationService, EvaluationService>();

    builder.Services.AddScoped<IRetrievalEvaluationService, RetrievalEvaluationService>();

    builder.Services.AddSingleton<EvaluationFailureAnalyzer>();

    builder.Services.AddScoped< IAnswerRelevanceEvaluationService,AnswerRelevanceEvaluationService>();

    builder.Services.AddScoped< IFaithfulnessEvaluationService,FaithfulnessEvaluationService>();


    builder.Services.AddScoped<IRetrievalEvaluationService,RetrievalEvaluationService>();

    builder.Services.AddScoped<IOcrService, TesseractOcrService>();

    builder.Services.AddScoped<IDocumentHashService, DocumentHashService>();
    builder.Services.AddScoped<
        IPdfTextExtractor,
        PdfTextExtractor>();
    builder.Services.AddScoped<ITextChunker, TextChunker>();

    builder.Services.AddHttpClient<IEmbeddingService, OllamaEmbeddingService>(
    client =>
    {
        client.BaseAddress = new Uri("http://localhost:11434/");
        client.Timeout = TimeSpan.FromMinutes(2);
    });

    builder.Services.AddHttpClient<IQdrantService, QdrantService>(
    client =>
    {
        client.BaseAddress = new Uri("http://localhost:6333/");
        client.Timeout = TimeSpan.FromMinutes(2);
    });

    builder.Services.AddHttpClient<IChatCompletionService, OllamaChatService>(
    client =>
    {
        client.BaseAddress = new Uri("http://localhost:11434/");
        client.Timeout = TimeSpan.FromMinutes(5);
    });


    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();

    var app = builder.Build();

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseHttpsRedirection();
    app.UseAuthorization();

    app.MapControllers();

    //app.MapGet("/evaluation/metrics-test",
    //(IRetrievalEvaluationService service) =>
    //{
    //    var retrievedChunks = new List<int> { 1, 3, 4 };
    //    var expectedChunks = new List<int> { 1, 2 };

    //    var precision = service.CalculatePrecisionAtK(
    //        retrievedChunks, expectedChunks);

    //    var recall = service.CalculateRecallAtK(
    //        retrievedChunks, expectedChunks);

    //    return Results.Ok(new
    //    {
    //        RetrievedChunks = retrievedChunks,
    //        ExpectedChunks = expectedChunks,
    //        PrecisionAtK = precision,
    //        RecallAtK = recall
    //    });
    //});

    await app.RunAsync();
}
catch (ReflectionTypeLoadException ex)
{
    Console.WriteLine("===== REFLECTION TYPE LOAD ERROR =====");

    foreach (var error in ex.LoaderExceptions)
    {
        Console.WriteLine(error?.ToString());
        Console.WriteLine("--------------------------------");
    }

    throw;
}
catch (Exception ex)
{
    Console.WriteLine(ex.ToString());
    throw;
}
