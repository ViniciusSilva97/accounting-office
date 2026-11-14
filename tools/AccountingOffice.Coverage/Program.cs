using System.Globalization;
using System.Xml.Linq;
using AccountingOffice.Coverage;

var verifyAsync = args.Contains("--verify-async", StringComparer.Ordinal);
var arguments = args.Where(value => value != "--verify-async").ToArray();
if (arguments.Length is < 1 or > 3 || args.Count(value => value == "--verify-async") > 1)
{
    Console.Error.WriteLine(
        "Uso: dotnet run --project tools/AccountingOffice.Coverage/ -- <resultados> [--minimum <percentual>] [--verify-async]");
    return 2;
}

var resultsPath = Path.GetFullPath(arguments[0]);
var minimum = 0d;
if (arguments.Length == 2 || (arguments.Length == 3 &&
    (!string.Equals(arguments[1], "--minimum", StringComparison.Ordinal) ||
     !double.TryParse(arguments[2], NumberStyles.Float, CultureInfo.InvariantCulture, out minimum)
     || !double.IsFinite(minimum) || minimum is < 0 or > 100)))
{
    Console.Error.WriteLine("O valor de --minimum deve ser um número no formato invariável.");
    return 2;
}

var reports = Directory.Exists(resultsPath)
    ? Directory.GetFiles(resultsPath, "coverage.cobertura.xml", SearchOption.AllDirectories)
    : [];
if (reports.Length == 0)
{
    Console.Error.WriteLine("Nenhum relatório coverage.cobertura.xml foi encontrado.");
    return 2;
}

var layers = new[] { "Domain", "Application", "Infrastructure", "Api" };
var hits = new Dictionary<(string File, int Line), int>();
var documents = new List<XDocument>();
foreach (var report in reports.Order(StringComparer.Ordinal))
{
    var document = XDocument.Load(report);
    documents.Add(document);
    var sources = document.Descendants("source")
        .Select(node => node.Value)
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .ToArray();
    foreach (var classNode in document.Descendants("class"))
    {
        var filename = NormalizeFilename(
            classNode.Attribute("filename")?.Value ?? "unknown",
            sources,
            layers);
        foreach (var lineNode in classNode.Element("lines")?.Elements("line") ?? [])
        {
            var number = int.Parse(lineNode.Attribute("number")!.Value, CultureInfo.InvariantCulture);
            var count = int.Parse(lineNode.Attribute("hits")?.Value ?? "0", CultureInfo.InvariantCulture);
            var key = (filename, number);
            hits[key] = Math.Max(hits.GetValueOrDefault(key), count);
        }
    }
}

if (verifyAsync)
{
    var missing = AsyncCoverageGuard.MissingExecutedMethods(documents);
    if (missing.Count > 0)
    {
        Console.Error.WriteLine("Instrumentação assíncrona ausente ou sem execução: " + string.Join(", ", missing));
        return 1;
    }
    Console.WriteLine("Instrumentação assíncrona dos serviços centrais validada.");
}

var totals = layers.ToDictionary(layer => layer, _ => (Covered: 0, Total: 0));
foreach (var ((filename, _), count) in hits)
{
    var layer = layers.FirstOrDefault(candidate =>
        filename.Contains($"AccountingOffice.{candidate}/", StringComparison.Ordinal));
    if (layer is null)
    {
        continue;
    }

    var current = totals[layer];
    totals[layer] = (current.Covered + (count > 0 ? 1 : 0), current.Total + 1);
}

var covered = totals.Values.Sum(value => value.Covered);
var total = totals.Values.Sum(value => value.Total);
var percentage = Percentage(covered, total);
var rows = new List<string>
{
    "## Cobertura .NET",
    "",
    "| Camada | Linhas | Cobertas | Cobertura |",
    "| --- | ---: | ---: | ---: |",
};
foreach (var layer in layers)
{
    var value = totals[layer];
    rows.Add($"| {layer} | {value.Total} | {value.Covered} | {Percentage(value.Covered, value.Total):F1}% |");
}

rows.Add($"| **Total** | **{total}** | **{covered}** | **{percentage:F1}%** |");
var summary = string.Join(Environment.NewLine, rows) + Environment.NewLine;
Console.WriteLine(summary);

var summaryPath = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
if (!string.IsNullOrWhiteSpace(summaryPath))
{
    File.AppendAllText(summaryPath, summary);
}

if (percentage + 1e-9 < minimum)
{
    Console.Error.WriteLine($"Cobertura {percentage:F1}% abaixo do mínimo {minimum:F1}%.");
    return 1;
}

return 0;

static string NormalizeFilename(
    string filename,
    IReadOnlyCollection<string> sources,
    IReadOnlyCollection<string> layers)
{
    var normalized = filename.Replace('\\', '/').TrimStart('/');
    foreach (var layer in layers)
    {
        var marker = $"AccountingOffice.{layer}/";
        var markerIndex = normalized.IndexOf(marker, StringComparison.Ordinal);
        if (markerIndex >= 0)
        {
            return normalized[markerIndex..];
        }
    }

    foreach (var source in sources)
    {
        var normalizedSource = source.Replace('\\', '/').TrimEnd('/');
        var sourceLayer = layers.FirstOrDefault(layer =>
            normalizedSource.EndsWith(
                $"AccountingOffice.{layer}",
                StringComparison.Ordinal));
        if (sourceLayer is not null)
        {
            return $"AccountingOffice.{sourceLayer}/{normalized}";
        }
    }

    return normalized;
}

static double Percentage(int covered, int total) => total == 0 ? 0d : covered * 100d / total;
