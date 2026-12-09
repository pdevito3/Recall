namespace Recall.Server.Domain.Support;

using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Resources;
using Resources.FileTelemetry;
using Serilog;

/// <summary>The zip goes straight to the caller, so that a full disk does not stop the download that shows why the disk is full.</summary>
public sealed partial class SupportBundle(FileTelemetryPlan? files, IEnumerable<KeyValuePair<string, string?>> settings, string environment, DateTimeOffset madeAt)
{
    private readonly ILogger _logger = Log.ForContext<SupportBundle>();

    public string FileName => $"recall-support-{madeAt:yyyyMMdd-HHmmss}.zip";

    public async Task WriteToAsync(Stream output, CancellationToken cancellationToken)
    {
        await using var zip = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken);
        await AddJsonAsync(zip, "settings.json", RedactedSettings.Of(settings), BundleJson.Default.SortedDictionaryStringString, cancellationToken);

        var skipped = new List<string>();
        if (files is not null)
        {
            await AddFolderAsync(zip, "logs", files.LogsDirectory, skipped, cancellationToken);
            await AddFolderAsync(zip, "telemetry", files.TelemetryDirectory, skipped, cancellationToken);
        }

        await AddJsonAsync(zip, "version.json", new VersionFile(
            Telemetry.ServiceVersion,
            RuntimeInformation.FrameworkDescription,
            RuntimeInformation.OSDescription,
            environment,
            madeAt,
            skipped), BundleJson.Default.VersionFile, cancellationToken);
    }

    private static async Task AddJsonAsync<T>(ZipArchive zip, string name, T value, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        await using var entry = await zip.CreateEntry(name, CompressionLevel.Fastest).OpenAsync(cancellationToken);
        await JsonSerializer.SerializeAsync(entry, value, typeInfo, cancellationToken);
    }

    private async Task AddFolderAsync(ZipArchive zip, string folderName, string directory, List<string> skipped, CancellationToken cancellationToken)
    {
        foreach (var file in RegularFilesIn(directory, folderName, skipped))
        {
            var name = $"{folderName}/{Path.GetFileName(file)}";
            try
            {
                await using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 81920, useAsync: true);
                await using var entry = await zip.CreateEntry(name, CompressionLevel.Fastest).OpenAsync(cancellationToken);
                await source.CopyToAsync(entry, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Skip(name, exception, skipped);
            }
        }
    }

    private string[] RegularFilesIn(string directory, string folderName, List<string> skipped)
    {
        if (!Directory.Exists(directory))
            return [];

        try
        {
            // .NET does not name the type of a file. A pipe has a length of 0, and its open waits for a writer. An empty file adds no line.
            return Directory.GetFiles(directory).Where(file => new FileInfo(file) is { Exists: true, LinkTarget: null, Length: > 0 }).ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Skip($"{folderName}/", exception, skipped);
            return [];
        }
    }

    private void Skip(string name, Exception exception, List<string> skipped)
    {
        _logger.Here().Warning(exception, "The support bundle skipped {Name}", name);
        skipped.Add(name);
    }

    private sealed record VersionFile(string Version, string Runtime, string OperatingSystem, string Environment, DateTimeOffset MadeAt, List<string> SkippedFiles);

    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(SortedDictionary<string, string>))]
    [JsonSerializable(typeof(VersionFile))]
    private sealed partial class BundleJson : JsonSerializerContext;
}
