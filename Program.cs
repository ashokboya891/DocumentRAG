
using System.Reflection;
using DocumentRAG.Services;
using DocumentRAG.Services.Interfaces;

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddControllers();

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
