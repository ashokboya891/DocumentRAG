
using DocumentRAG.Services.Interfaces;
using PDFtoImage;
using SkiaSharp;
using System.Diagnostics;

namespace DocumentRAG.Services;

public class TesseractOcrService : IOcrService
{
    private const string TesseractPath =
        @"C:\Program Files\Tesseract-OCR\tesseract.exe";
    

public async Task<string> ExtractTextFromPdfAsync(Stream pdfStream)
{
    if (pdfStream == null || !pdfStream.CanRead)
        throw new ArgumentException("Invalid PDF stream.");

    using var memoryStream = new MemoryStream();
    await pdfStream.CopyToAsync(memoryStream);
    memoryStream.Position = 0;

    var extractedPages = new List<string>();

    var pageNumber = 0;

    foreach (var bitmap in Conversion.ToImages(memoryStream))
    {
        using (bitmap)
        {
            pageNumber++;

            var imagePath = Path.Combine(
                Path.GetTempPath(),
                $"{Guid.NewGuid()}.png");

            try
            {
                using (var image = File.Create(imagePath))
                {
                    using var encodedImage =
                        bitmap.Encode(SKEncodedImageFormat.Png, 100);

                    encodedImage.SaveTo(image);
                }

                var pageText =
                    await ExtractTextFromImageAsync(imagePath);

                extractedPages.Add(
                    $"Page {pageNumber}\n{pageText}");
            }
            finally
            {
                if (File.Exists(imagePath))
                    File.Delete(imagePath);
            }
        }
    }

    return string.Join(
        Environment.NewLine,
        extractedPages);
}


public async Task<string> ExtractTextFromImageAsync(string imagePath)
    {
        if (!File.Exists(imagePath))
            throw new FileNotFoundException("Image file not found.", imagePath);

        if (!File.Exists(TesseractPath))
            throw new FileNotFoundException(
                "Tesseract executable not found.", TesseractPath);

        var startInfo = new ProcessStartInfo
        {
            FileName = TesseractPath,
            Arguments = $"\"{imagePath}\" stdout -l eng",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process { StartInfo = startInfo };

        process.Start();

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        var extractedText = await outputTask;
        var error = await errorTask;

        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"Tesseract OCR failed: {error}");

        return extractedText.Trim();
    }

}
