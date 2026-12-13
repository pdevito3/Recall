namespace Recall.AppHost;

public static class LocalTranscription
{
    public static IResourceBuilder<ProjectResource> WithLocalTranscription(this IResourceBuilder<ProjectResource> server)
    {
        var builder = server.ApplicationBuilder;
        if (!builder.ExecutionContext.IsRunMode)
            return server;

        server.WithEnvironment("Transcription__ModelRoot", ModelsSharedByEachStackOfTheUser());

        var outputFolder = Path.GetRelativePath(builder.AppHostDirectory, AppContext.BaseDirectory);
        var workerProject = Path.GetDirectoryName(new Projects.Recall_Transcriber().ProjectPath)!;
        server.WithEnvironment("Transcription__WorkerPath", Path.Combine(workerProject, outputFolder, "Recall.Transcriber.dll"));

        if (OnPath("ffmpeg") is { } ffmpeg)
            server.WithEnvironment("Transcription__FfmpegPath", ffmpeg);

        return server;
    }

    private static string ModelsSharedByEachStackOfTheUser()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
        if (appData.Length == 0)
            throw new InvalidOperationException("The AppHost found no local app data folder of the user for the speech model. Set HOME.");

        return Path.Combine(appData, "Recall", "models");
    }

    private static string? OnPath(string program)
        => (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => Path.Combine(folder, program))
            .FirstOrDefault(File.Exists);
}
