namespace Recall.UnitTests;

internal static class TestConstraints
{
    // TUnit runs test classes in parallel in one process. Aspire reads the Kestrel endpoints of a project from
    // appsettings.{environment}.json with the environment from the ASPNETCORE_ENVIRONMENT variable of the process, and no
    // builder option replaces it. So PortTableTests sets that variable, and each class that builds a host, which reads
    // the variable, must not run at the same time.
    public const string HostEnvironment = nameof(HostEnvironment);

    // A class of the Server takes its logger from the static Log.Logger when it is made, so a test swaps Log.Logger for a
    // sink of its own. The AppHost entry point also writes Log.Logger, and DistributedApplicationTestingBuilder runs that
    // entry point. Each class that swaps or writes Log.Logger must not run at the same time, or the class under test can
    // take the logger of the other test, and the sink of the test gets no line.
    public const string StaticLogger = nameof(StaticLogger);
}
