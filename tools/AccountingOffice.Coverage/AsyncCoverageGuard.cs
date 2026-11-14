using System.Globalization;
using System.Xml.Linq;

namespace AccountingOffice.Coverage;

public static class AsyncCoverageGuard
{
    private static readonly (string File, string Type, string Method)[] Required =
    [
        ("AccountingOffice.Infrastructure/Routines/FiscalRoutineService.cs", "AccountingOffice.Infrastructure.Routines.FiscalRoutineService", "GetAsync"),
        ("AccountingOffice.Infrastructure/Routines/FiscalRoutineService.cs", "AccountingOffice.Infrastructure.Routines.FiscalRoutineService", "CompleteAsync"),
        ("AccountingOffice.Infrastructure/Routines/FiscalDeadlineAlertService.cs", "AccountingOffice.Infrastructure.Routines.FiscalDeadlineAlertService", "ProcessAsync"),
        ("AccountingOffice.Application/BusinessFiles/ProcessBusinessFileHandler.cs", "AccountingOffice.Application.BusinessFiles.ProcessBusinessFileHandler", "AnalyzeAsync"),
    ];

    public static IReadOnlyList<string> MissingExecutedMethods(IEnumerable<XDocument> reports)
    {
        var classes = reports.SelectMany(report => report.Descendants("class")).ToArray();
        return Required.Where(target => !classes.Any(node => Matches(node, target)))
            .Select(target => target.Type + "." + target.Method).ToArray();
    }

    private static bool Matches(XElement node, (string File, string Type, string Method) target)
    {
        var filename = (node.Attribute("filename")?.Value ?? "").Replace('\\', '/');
        var type = node.Attribute("name")?.Value ?? "";
        if (!filename.EndsWith(target.File, StringComparison.Ordinal)
            || (type != target.Type && !type.StartsWith(target.Type + "/", StringComparison.Ordinal)
                && !type.StartsWith(target.Type + "+", StringComparison.Ordinal))) return false;

        // Coverlet pode representar o corpo na classe original ou na state machine do compilador.
        return (type.Contains("<" + target.Method + ">", StringComparison.Ordinal) && HasHits(node.Element("lines")))
            || (type == target.Type && node.Element("methods")?.Elements("method")
                .Any(method => method.Attribute("name")?.Value == target.Method && HasHits(method.Element("lines"))) == true);
    }

    private static bool HasHits(XElement? lines) => lines?.Elements("line").Any(line =>
        int.TryParse(line.Attribute("hits")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hits) && hits > 0) == true;
}
