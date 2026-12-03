namespace Recall.UnitTests.Databases;

using Recall.Server.Databases.Sqlite;
using Shouldly;

public class SqlQueryTextTests
{
    [Test]
    [Arguments(true, false, 5, false)]
    [Arguments(false, false, 5, true)]
    [Arguments(true, true, 5, true)]
    [Arguments(true, false, 100, true)]
    [Arguments(true, false, 99, false)]
    public void a_span_keeps_the_sql_text_of_an_untagged_failed_or_slow_command(bool named, bool failed, int milliseconds, bool keeps)
    {
        // Arrange
        var duration = TimeSpan.FromMilliseconds(milliseconds);

        // Act
        var kept = SqlSpanInterceptor.KeepsQueryText(named, failed, duration);

        // Assert
        kept.ShouldBe(keeps);
    }
}
