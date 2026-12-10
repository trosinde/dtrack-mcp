using DTrackMcp.Core.Writes;

namespace DTrackMcp.Tests;

public sealed class PreviewStoreTests
{
    private static WritePreview Preview(string id, DateTimeOffset now, int minutes = 15) => new()
    {
        Id = id,
        Tool = "dtrack_set_analysis",
        Phrase = "set ‹not affected› for CVE-2021-44832 in Atlas / Alpha / Alpha 3.2",
        ConnectionId = "c1",
        ConnectionName = "PROD",
        CreatedAt = now,
        ExpiresAt = now.AddMinutes(minutes),
        Targets = [],
    };

    [Fact]
    public void Preview_expires_and_is_taken_once()
    {
        var time = new ManualTime(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var store = new PreviewStore(time);
        store.Add(Preview("p-00000001", time.Now));
        store.Add(Preview("p-00000002", time.Now));

        Assert.NotNull(store.Take("p-00000001"));
        Assert.Null(store.Take("p-00000001"));

        time.Now = time.Now.AddMinutes(15);
        Assert.Null(store.Peek("p-00000002"));
        Assert.Null(store.Take("p-00000002"));
    }

    [Fact]
    public void Ids_look_like_p_and_eight_hex()
    {
        Assert.Matches("^p-[0-9a-f]{8}$", PreviewStore.NewId());
        Assert.Matches("^j-[0-9a-f]{8}$", JobStore.NewId());
    }
}

public sealed class JobStoreTests
{
    [Fact]
    public void Jobs_round_trip_and_expire_after_30_days()
    {
        using var dir = new TempDir();
        var time = new ManualTime(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
        var store = new JobStore(dir.AppPaths, time);
        var job = new WriteJob
        {
            JobId = "j-0419aaaa",
            Time = time.Now,
            Client = "Claude Code",
            User = "mmuster",
            Tool = "dtrack_copy_analysis",
            Summary = "copy ‹not affected› for CVE-2021-44832 from Alpha 3.1 to 2 versions of Alpha",
            Findings =
            [
                new JobFinding("c1:v1", "Atlas / Alpha / Alpha 3.2", "CVE-2021-44832", "org.apache.logging.log4j:log4j-core@2.17.1", WriteResult.Done, null, "IN_TRIAGE", "NOT_AFFECTED"),
                new JobFinding("c2:v1", "Atlas / Alpha / Alpha 3.0", "CVE-2021-44832", "org.apache.logging.log4j:log4j-core@2.14.1", WriteResult.Skipped, WriteReasons.AlreadyAssessed, "EXPLOITABLE"),
            ],
        };
        store.Save(job);
        store.Save(job with { JobId = "j-old00000", Time = time.Now.AddDays(-31) });

        var loaded = store.Get("j-0419aaaa")!;
        Assert.Equal((1, 1, 0), (loaded.Done, loaded.Skipped, loaded.Failed));
        Assert.Equal("mmuster", loaded.User);
        Assert.Equal(["Atlas / Alpha / Alpha 3.0", "Atlas / Alpha / Alpha 3.2"], loaded.Projects);
        Assert.Equal(2, store.List().Count);
        Assert.Null(store.Get("../secrets"));

        Assert.Equal(1, store.Cleanup());
        Assert.Equal(["j-0419aaaa"], store.List().Select(j => j.JobId));
    }

    [Fact]
    public void Job_file_holds_no_comment_or_details_text()
    {
        using var dir = new TempDir();
        var store = new JobStore(dir.AppPaths);
        store.Save(new WriteJob { JobId = "j-00000001", Summary = "set ‹false positive› for CVE-2021-44228 in Lab Secret 1.0", Findings = [] });
        var raw = File.ReadAllText(store.FileFor("j-00000001"));
        Assert.DoesNotContain("comment", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("details", raw, StringComparison.OrdinalIgnoreCase);
    }
}
