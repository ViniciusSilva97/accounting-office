using System.Xml.Linq;
using AccountingOffice.Coverage;
using Xunit;

namespace AccountingOffice.CoverageTests;

public sealed class AsyncCoverageGuardTests
{
    [Fact]
    public void Constructors_and_synchronous_helpers_do_not_hide_missing_async_bodies()
    {
        var report = XDocument.Parse("""
            <coverage><class name="AccountingOffice.Infrastructure.Routines.FiscalRoutineService"
              filename="AccountingOffice.Infrastructure/Routines/FiscalRoutineService.cs">
              <methods><method name=".ctor"><lines><line hits="2" /></lines></method></methods>
              <lines><line hits="2" /></lines>
            </class></coverage>
            """);
        Assert.Equal(4, AsyncCoverageGuard.MissingExecutedMethods([report]).Count);
    }

    [Theory]
    [InlineData("/", "1", 0)]
    [InlineData("+", "1", 0)]
    [InlineData("/", "0", 4)]
    public void State_machines_require_executed_body_lines(string separator, string hits, int missing)
    {
        Assert.Equal(missing, AsyncCoverageGuard.MissingExecutedMethods([Report(separator, hits)]).Count);
    }

    [Fact]
    public void Any_executing_report_is_enough_and_paths_can_be_absolute()
    {
        var covered = Report("/", "1");
        foreach (var node in covered.Descendants("class"))
            node.SetAttributeValue("filename", "C:\\checkout\\" + node.Attribute("filename")!.Value.Replace('/', '\\'));
        Assert.Empty(AsyncCoverageGuard.MissingExecutedMethods([Report("/", "0"), covered]));
    }

    [Fact]
    public void Original_class_method_representation_is_supported()
    {
        var report = Report("/", "1");
        foreach (var node in report.Descendants("class"))
        {
            var name = node.Attribute("name")!.Value;
            var marker = name.IndexOf("/<", StringComparison.Ordinal);
            var method = name[(marker + 2)..name.IndexOf('>')];
            node.SetAttributeValue("name", name[..marker]);
            node.Add(new XElement("methods", new XElement("method", new XAttribute("name", method),
                new XElement("lines", new XElement("line", new XAttribute("hits", "1"))))));
        }
        Assert.Empty(AsyncCoverageGuard.MissingExecutedMethods([report]));
    }

    private static XDocument Report(string separator, string hits)
    {
        var entries = new[]
        {
            ("Infrastructure/Routines/FiscalRoutineService.cs", "Infrastructure.Routines.FiscalRoutineService", "GetAsync"),
            ("Infrastructure/Routines/FiscalRoutineService.cs", "Infrastructure.Routines.FiscalRoutineService", "CompleteAsync"),
            ("Infrastructure/Routines/FiscalDeadlineAlertService.cs", "Infrastructure.Routines.FiscalDeadlineAlertService", "ProcessAsync"),
            ("Application/BusinessFiles/ProcessBusinessFileHandler.cs", "Application.BusinessFiles.ProcessBusinessFileHandler", "AnalyzeAsync"),
        };
        return new XDocument(new XElement("coverage", entries.Select(entry => new XElement("class",
            new XAttribute("name", "AccountingOffice." + entry.Item2 + separator + "<" + entry.Item3 + ">d__1"),
            new XAttribute("filename", "AccountingOffice." + entry.Item1),
            new XElement("lines", new XElement("line", new XAttribute("hits", hits)))))));
    }
}
