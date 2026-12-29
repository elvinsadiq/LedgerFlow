using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LedgerFlow.Core.Accounts;
using LedgerFlow.Core.Entries;
using LedgerFlow.Core.Reports;
using LedgerFlow.Core.Statements;
using Xunit;

namespace LedgerFlow.Tests.Integration;

[Collection(PostgresCollection.Name)]
public sealed class PostgresConcurrencyAndQueryTests(PostgresContainerFixture fixture)
{
    [Fact]
    public async Task BidirectionalConcurrentTransfers_32Workers_CompleteWithoutDeadlockAndPreserveZeroSum()
    {
        await using var factory = await fixture.CreateFactoryAsync();
        using var client = factory.CreateClient();

        var alpha = await CreateAccountAsync(client, "ACCT-ALPHA", "Alpha Cash", AccountCategory.Asset, "USD");
        var beta = await CreateAccountAsync(client, "ACCT-BETA", "Beta Cash", AccountCategory.Asset, "USD");
        var equity = await CreateAccountAsync(client, "FUNDING-EQ", "Funding Equity", AccountCategory.Equity, "USD");

        var seedResp = await PostEntryAsync(
            client,
            "seed-funding",
            "SEED-1",
            "USD",
            [
                new(alpha.Id, EntryDirection.Debit, 100_000),
                new(beta.Id, EntryDirection.Debit, 100_000),
                new(equity.Id, EntryDirection.Credit, 200_000),
            ]);
        Assert.Equal(HttpStatusCode.Created, seedResp.StatusCode);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = new Task<HttpResponseMessage>[32];

        for (var i = 0; i < 32; i++)
        {
            var index = i;
            tasks[i] = Task.Run(async () =>
            {
                await gate.Task;
                if (index % 2 == 0)
                {
                    return await PostEntryAsync(
                        client,
                        $"xfer-a-to-b-{index}",
                        $"A2B-{index}",
                        "USD",
                        [
                            new(alpha.Id, EntryDirection.Credit, 1_000),
                            new(beta.Id, EntryDirection.Debit, 1_000),
                        ]);
                }

                // Reverse line ordering puts Beta first in the request payload to verify lock sorting.
                return await PostEntryAsync(
                    client,
                    $"xfer-b-to-a-{index}",
                    $"B2A-{index}",
                    "USD",
                    [
                        new(beta.Id, EntryDirection.Credit, 750),
                        new(alpha.Id, EntryDirection.Debit, 750),
                    ]);
            });
        }

        gate.SetResult();
        var responses = await Task.WhenAll(tasks);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));

        var alphaAfter = await GetAccountAsync(client, alpha.Id);
        var betaAfter = await GetAccountAsync(client, beta.Id);
        Assert.Equal(96_000, alphaAfter.BalanceMinor);
        Assert.Equal(104_000, betaAfter.BalanceMinor);
        Assert.Equal(200_000, alphaAfter.BalanceMinor + betaAfter.BalanceMinor);

        var trial = await client.GetFromJsonAsync<TrialBalanceReport>(
            "/api/v1/reports/trial-balance?currency=USD",
            LedgerApiFactory.JsonOptions);
        Assert.NotNull(trial);
        var usdTotal = Assert.Single(trial.Totals);
        Assert.True(usdTotal.IsBalanced);
        Assert.Equal(228_000, usdTotal.TotalDebitsMinor);
        Assert.Equal(228_000, usdTotal.TotalCreditsMinor);
    }

    [Fact]
    public async Task ParallelDuplicateIdempotencyKey_AppliesEntryOnceAndRejectsMismatchedPayload()
    {
        await using var factory = await fixture.CreateFactoryAsync();
        using var client = factory.CreateClient();

        var cash = await CreateAccountAsync(client, "CASH-IDEM", "Cash", AccountCategory.Asset, "USD");
        var revenue = await CreateAccountAsync(client, "REV-IDEM", "Revenue", AccountCategory.Revenue, "USD");

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, 16)
            .Select(_ => Task.Run(async () =>
            {
                await gate.Task;
                return await PostEntryAsync(
                    client,
                    "race-idem-same",
                    "INV-RACE",
                    "USD",
                    [
                        new(cash.Id, EntryDirection.Debit, 5_000),
                        new(revenue.Id, EntryDirection.Credit, 5_000),
                    ]);
            }))
            .ToArray();

        gate.SetResult();
        var responses = await Task.WhenAll(tasks);

        var created = responses.Where(r => r.StatusCode == HttpStatusCode.Created).ToArray();
        var replayed = responses.Where(r => r.StatusCode == HttpStatusCode.OK).ToArray();

        Assert.Single(created);
        Assert.Equal(15, replayed.Length);
        Assert.False(created[0].Headers.Contains("Idempotent-Replayed"));
        Assert.All(replayed, r =>
        {
            Assert.True(r.Headers.TryGetValues("Idempotent-Replayed", out var values));
            Assert.Contains("true", values);
        });

        var entryIds = new HashSet<Guid>();
        foreach (var response in responses)
        {
            var payload = await response.Content.ReadFromJsonAsync<JournalEntryResponse>(LedgerApiFactory.JsonOptions);
            Assert.NotNull(payload);
            entryIds.Add(payload.Id);
        }

        Assert.Single(entryIds);

        var conflict = await PostEntryAsync(
            client,
            "race-idem-same",
            "INV-RACE",
            "USD",
            [
                new(cash.Id, EntryDirection.Debit, 9_999),
                new(revenue.Id, EntryDirection.Credit, 9_999),
            ]);

        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var problemJson = await conflict.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("idempotency_key_conflict", problemJson.GetProperty("code").GetString());

        var cashAfter = await GetAccountAsync(client, cash.Id);
        Assert.Equal(5_000, cashAfter.BalanceMinor);
    }

    [Fact]
    public async Task StatementKeysetPagination_WithIdenticalTimestamps_TraversesAllLinesViaUuidTieBreaker()
    {
        var frozenTime = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        await using var factory = await fixture.CreateFactoryAsync(new FixedTimeProvider(frozenTime));
        using var client = factory.CreateClient();

        var cash = await CreateAccountAsync(client, "CASH-TIE", "Cash Tie", AccountCategory.Asset, "USD");
        var revenue = await CreateAccountAsync(client, "REV-TIE", "Revenue Tie", AccountCategory.Revenue, "USD");

        long[] postedAmounts = [100, 200, 300, 400, 500];
        for (var i = 0; i < postedAmounts.Length; i++)
        {
            var resp = await PostEntryAsync(
                client,
                $"tie-entry-{i}",
                $"TIE-{i}",
                "USD",
                [
                    new(cash.Id, EntryDirection.Debit, postedAmounts[i]),
                    new(revenue.Id, EntryDirection.Credit, postedAmounts[i]),
                ]);
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        }

        var page1 = await client.GetFromJsonAsync<StatementPage>(
            $"/api/v1/accounts/{cash.Id}/statement?limit=2",
            LedgerApiFactory.JsonOptions);
        Assert.NotNull(page1);
        Assert.Equal(2, page1.Lines.Count);
        Assert.NotNull(page1.NextCursor);

        var page2 = await client.GetFromJsonAsync<StatementPage>(
            $"/api/v1/accounts/{cash.Id}/statement?limit=2&cursor={Uri.EscapeDataString(page1.NextCursor)}",
            LedgerApiFactory.JsonOptions);
        Assert.NotNull(page2);
        Assert.Equal(2, page2.Lines.Count);
        Assert.NotNull(page2.NextCursor);

        var page3 = await client.GetFromJsonAsync<StatementPage>(
            $"/api/v1/accounts/{cash.Id}/statement?limit=2&cursor={Uri.EscapeDataString(page2.NextCursor)}",
            LedgerApiFactory.JsonOptions);
        Assert.NotNull(page3);
        Assert.Single(page3.Lines);
        Assert.Null(page3.NextCursor);

        var allLines = page1.Lines.Concat(page2.Lines).Concat(page3.Lines).ToArray();
        Assert.Equal(5, allLines.Length);
        Assert.All(allLines, line => Assert.Equal(frozenTime, line.PostedAt));
        Assert.Equal(5, allLines.Select(line => line.LineId).Distinct().Count());
        Assert.Equal(postedAmounts, allLines.Select(line => line.AmountMinor).OrderBy(x => x).ToArray());

        for (var i = 1; i < allLines.Length; i++)
        {
            Assert.True(
                string.CompareOrdinal(allLines[i - 1].LineId.ToString("N"), allLines[i].LineId.ToString("N")) > 0);
        }
    }

    [Fact]
    public async Task MultiCurrencyTrialBalanceAndDailyVolume_ReconcileAcrossCategories()
    {
        var fixedNow = new DateTimeOffset(2026, 12, 15, 16, 45, 0, TimeSpan.Zero);
        await using var factory = await fixture.CreateFactoryAsync(new FixedTimeProvider(fixedNow));
        using var client = factory.CreateClient();

        var health = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        var usdCash = await CreateAccountAsync(client, "USD-CASH", "USD Cash", AccountCategory.Asset, "USD");
        var usdExpense = await CreateAccountAsync(client, "USD-EXP", "USD Expense", AccountCategory.Expense, "USD");
        var usdRevenue = await CreateAccountAsync(client, "USD-REV", "USD Revenue", AccountCategory.Revenue, "USD");
        var eurCash = await CreateAccountAsync(client, "EUR-CASH", "EUR Cash", AccountCategory.Asset, "EUR");
        var eurRevenue = await CreateAccountAsync(client, "EUR-REV", "EUR Revenue", AccountCategory.Revenue, "EUR");

        Assert.Equal(HttpStatusCode.Created, (await PostEntryAsync(
            client,
            "mc-usd-1",
            "MC-USD-1",
            "USD",
            [new(usdCash.Id, EntryDirection.Debit, 7_500), new(usdRevenue.Id, EntryDirection.Credit, 7_500)])).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await PostEntryAsync(
            client,
            "mc-usd-2",
            "MC-USD-2",
            "USD",
            [new(usdExpense.Id, EntryDirection.Debit, 1_500), new(usdCash.Id, EntryDirection.Credit, 1_500)])).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await PostEntryAsync(
            client,
            "mc-eur-1",
            "MC-EUR-1",
            "EUR",
            [new(eurCash.Id, EntryDirection.Debit, 4_200), new(eurRevenue.Id, EntryDirection.Credit, 4_200)])).StatusCode);

        var trialAll = await client.GetFromJsonAsync<TrialBalanceReport>(
            "/api/v1/reports/trial-balance",
            LedgerApiFactory.JsonOptions);
        Assert.NotNull(trialAll);
        Assert.Equal(2, trialAll.Totals.Count);

        var eurTotal = Assert.Single(trialAll.Totals, t => t.Currency == "EUR");
        Assert.True(eurTotal.IsBalanced);
        Assert.Equal(4_200, eurTotal.TotalDebitsMinor);
        Assert.Equal(4_200, eurTotal.TotalCreditsMinor);

        var usdTotal = Assert.Single(trialAll.Totals, t => t.Currency == "USD");
        Assert.True(usdTotal.IsBalanced);
        Assert.Equal(9_000, usdTotal.TotalDebitsMinor);
        Assert.Equal(9_000, usdTotal.TotalCreditsMinor);

        var trialEur = await client.GetFromJsonAsync<TrialBalanceReport>(
            "/api/v1/reports/trial-balance?currency=EUR",
            LedgerApiFactory.JsonOptions);
        Assert.NotNull(trialEur);
        Assert.All(trialEur.Rows, row => Assert.Equal("EUR", row.Currency));
        Assert.Single(trialEur.Totals);

        var daily = await client.GetFromJsonAsync<DailyVolumeBucket[]>(
            "/api/v1/reports/daily-volume?from=2026-12-15&to=2026-12-15",
            LedgerApiFactory.JsonOptions);
        Assert.NotNull(daily);

        var usdDaily = Assert.Single(daily, bucket => bucket.Currency == "USD");
        Assert.Equal("2026-12-15", usdDaily.Day);
        Assert.Equal(2, usdDaily.EntryCount);
        Assert.Equal(9_000, usdDaily.VolumeMinor);

        var eurDaily = Assert.Single(daily, bucket => bucket.Currency == "EUR");
        Assert.Equal("2026-12-15", eurDaily.Day);
        Assert.Equal(1, eurDaily.EntryCount);
        Assert.Equal(4_200, eurDaily.VolumeMinor);
    }

    private static async Task<AccountResponse> CreateAccountAsync(
        HttpClient client,
        string code,
        string name,
        AccountCategory category,
        string currency)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/accounts",
            new { code, name, category, currency },
            LedgerApiFactory.JsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<AccountResponse>(LedgerApiFactory.JsonOptions);
        Assert.NotNull(created);
        return created;
    }

    private static async Task<AccountResponse> GetAccountAsync(HttpClient client, Guid id)
    {
        var account = await client.GetFromJsonAsync<AccountResponse>(
            $"/api/v1/accounts/{id}",
            LedgerApiFactory.JsonOptions);
        Assert.NotNull(account);
        return account;
    }

    private static Task<HttpResponseMessage> PostEntryAsync(
        HttpClient client,
        string idempotencyKey,
        string reference,
        string currency,
        PostJournalLineCommand[] lines)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/entries")
        {
            Content = JsonContent.Create(
                new { reference, currency, lines },
                options: LedgerApiFactory.JsonOptions),
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return client.SendAsync(request);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
