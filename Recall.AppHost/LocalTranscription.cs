namespace Recall.AppHost;

public static class LocalTranscription
{
    public static IResourceBuilder<ProjectResource> WithLocalTranscription(this IResourceBuilder<ProjectResource> server)
    {
        var builder = server.ApplicationBuilder;
        if (!builder.ExecutionContext.IsRunMode)
            return server;

        var outputFolder = Path.GetRelativePath(builder.AppHostDirectory, AppContext.BaseDirectory);
        var workerProject = Path.GetDirectoryName(new Projects.Recall_Transcriber().ProjectPath)!;
        server.WithEnvironment("Transcription__WorkerPath", Path.Combine(workerProject, outputFolder, "Recall.Transcriber.dll"));

        if (OnPath("ffmpeg") is { } ffmpeg)
            server.WithEnvironment("Transcription__FfmpegPath", ffmpeg);

        return server;
    }

    private static string? OnPath(string program)
        => (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => Path.Combine(folder, program))
            .FirstOrDefault(File.Exists);
}
