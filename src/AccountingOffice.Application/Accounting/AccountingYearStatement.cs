namespace AccountingOffice.Application.Accounting;

public sealed record AccountingYearMonth(DateOnly Period, ReportingFramework? Framework,
    string Status, int Revision, IReadOnlyList<MicroRow> Rows)
{
    public bool Complete => Rows.Count > 0;
    public decimal? NetResult => Complete ? Rows[^1].Amount : null;
}

public sealed record AccountingYearStatement(int Year, ReportingFramework? Framework,
    IReadOnlyList<AccountingYearMonth> Months, IReadOnlyList<MicroRow> Rows)
{
    public bool Complete => Rows.Count > 0;
    public int ReadyMonths => Months.Count(month => month.Complete);

    public bool CanCompare(AccountingYearStatement? previous) =>
        Complete && previous is { Complete: true } && previous.Year == Year - 1 && previous.Framework == Framework;

    public static async Task<AccountingYearStatement> ReadAsync(IAccountingMonthService months, Guid actorId,
        Guid clientId, int year, FrameworkTimeline timeline, CancellationToken ct)
    {
        var periods = new List<AccountingYearMonth>();
        for (var number = 1; number <= 12; number++)
        {
            var period = new DateOnly(year, number, 1);
            var framework = timeline.At(period)?.Model;
            var result = AccountingPeriodResult.From(await months.ReadTrialBalanceAsync(actorId, clientId, period, ct));
            if (!result.HasMonth)
            {
                periods.Add(new(period, framework, "Competência não aberta", 0, []));
                continue;
            }

            if (framework is null || !Enum.IsDefined(framework.Value))
            {
                periods.Add(new(period, framework, "Modelo contábil não definido", 0, []));
                continue;
            }

            var hasMovement = result.Revenues.Count + result.CostsAndExpenses.Count > 0;
            int revision = 0;
            IReadOnlyList<MicroRow> rows;
            if (framework == ReportingFramework.Full)
            {
                var saved = hasMovement
                    ? await months.ReadClassificationAsync(actorId, clientId, period, ct)
                    : new ResultClassification(0, new Dictionary<string, ResultCategory>());
                revision = saved.Revision;
                var classified = ClassifiedResult.From(result, saved.Categories);
                rows = classified.Pending == 0
                    ? ClassifiedResult.Summary(classified, null).Select((row, index) => new MicroRow(row.Label, row.Current!.Value, index is 0 or 2 or 5 or 7)).ToArray()
                    : [];
            }
            else
            {
                var saved = hasMovement
                    ? await months.ReadMicroMappingAsync(actorId, clientId, period, framework.Value, ct)
                    : new MicroMapping(0, new Dictionary<string, MicroLine>());
                revision = saved.Revision;
                rows = MicroStatement.From(result, saved.Lines, framework.Value).Rows;
            }

            if (hasMovement && (revision <= 0 || rows.Count == 0))
                periods.Add(new(period, framework, "Classificação pendente", revision, []));
            else
            {
                if (rows.Count == 0 || rows[^1].Amount != result.NetResult)
                    throw new InvalidOperationException("O resultado mensal não confere com a DRE.");
                periods.Add(new(period, framework, hasMovement ? "Classificação completa" : "Sem movimento de resultado", revision, rows));
            }
        }

        return Consolidate(year, periods);
    }

    public static AccountingYearStatement Consolidate(int year, IReadOnlyList<AccountingYearMonth> months)
    {
        if (months.Count != 12 ||
            !months.Select(month => month.Period).SequenceEqual(Enumerable.Range(1, 12).Select(i => new DateOnly(year, i, 1))))
            throw new ArgumentException("Informe as doze competências do exercício em ordem.", nameof(months));

        var framework = months[0].Framework;
        if (framework is null || months.Any(month => month.Framework != framework))
            return new(year, null, months, []);
        if (months.Any(month => !month.Complete))
            return new(year, framework, months, []);

        var schema = months[0].Rows;
        if (months.Any(month => !month.Rows.Select(row => row.Label).SequenceEqual(schema.Select(row => row.Label))))
            throw new InvalidOperationException("As rubricas mensais não são comparáveis.");

        var rows = schema.Select((row, index) => row with
        {
            Amount = months.Sum(month => month.Rows[index].Amount)
        }).ToArray();

        return new(year, framework, months, rows);
    }
}
