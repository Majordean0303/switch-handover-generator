using SwitchHandover.Core.Models;
using SwitchHandover.Core.Services;

namespace SwitchHandover.Tests;

/// <summary>Bad, duplicate and missing capture files are reported per file instead of failing the run.</summary>
public class SourceHandlingTests
{
    static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "access.txt");

    static string TempDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "shg_src_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    [Fact]
    public void Bad_files_are_listed_and_good_files_still_parse()
    {
        var d = TempDir();
        try
        {
            var junk = Path.Combine(d, "notes.txt");
            File.WriteAllText(junk, "meeting notes, nothing from a switch here");
            var empty = Path.Combine(d, "empty.log");
            File.WriteAllText(empty, "");
            File.WriteAllBytes(Path.Combine(d, "photo.png"), [1, 2, 3]);
            File.Copy(Fixture, Path.Combine(d, "access.txt"));
            var missing = Path.Combine(d, "gone.txt");

            var a = HandoverAnalysis.FromFiles([d, missing], new("Lab"));

            Assert.Single(a.Switches);
            Assert.DoesNotContain(a.Switches, s => s.Hostname == "N/A");
            Assert.Contains(a.Sources, s => s.File == "access.txt" && s.Status == SourceResult.Parsed && s.Hostname == "ACCESS-01");
            Assert.Contains(a.Sources, s => s.File == "notes.txt" && s.Status == SourceResult.NotRecognised);
            Assert.Contains(a.Sources, s => s.File == "empty.log" && s.Status == SourceResult.Skipped);
            Assert.Contains(a.Sources, s => s.File == "photo.png" && s.Status == SourceResult.Skipped);
            Assert.Contains(a.Sources, s => s.Source == "gone.txt" && s.Status == SourceResult.Failed && s.Detail.Contains("not found"));
            Assert.True(a.Sources.TakeWhile(s => s.IsProblem).Count() == a.Sources.Count(s => s.IsProblem), "problems are listed first");
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void Duplicate_capture_of_one_device_keeps_the_newest_file_only()
    {
        var d = TempDir();
        try
        {
            var older = Path.Combine(d, "access_old.txt");
            var newer = Path.Combine(d, "access_new.txt");
            File.Copy(Fixture, older);
            File.Copy(Fixture, newer);
            File.SetLastWriteTimeUtc(older, DateTime.UtcNow.AddDays(-3));
            File.SetLastWriteTimeUtc(newer, DateTime.UtcNow);

            var a = HandoverAnalysis.FromFiles([d], new("Lab"));

            Assert.Single(a.Switches);
            Assert.Equal(2, a.Ports.Count);
            var dup = Assert.Single(a.Sources, s => s.Status == SourceResult.Duplicate);
            Assert.Equal("access_old.txt", dup.File);
            Assert.Contains("access_new.txt", dup.Detail);
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void Selection_with_no_usable_capture_explains_each_file()
    {
        var d = TempDir();
        try
        {
            File.WriteAllText(Path.Combine(d, "a.txt"), "hello");
            File.WriteAllText(Path.Combine(d, "b.txt"), "world");
            var ex = Assert.Throws<CaptureSourceException>(() => HandoverAnalysis.FromFiles([d], new("Lab")));
            Assert.Equal(2, ex.Sources.Count(s => s.Status == SourceResult.NotRecognised));
            Assert.Contains("a.txt", ex.Message);
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void Seed_parser_reports_invalid_entries_with_reasons()
    {
        var r = IpTargetParser.Parse("10.0.0.1, 10.0.0.0/16\n10.1.1\n300.1.1.1\ncore-sw1\nbad host!\n192.168.1.50-10");
        // "bad host!" is two entries on one line: "bad" is a usable hostname, "host!" is not.
        Assert.Equal(["10.0.0.1", "core-sw1", "bad"], r.Targets);
        Assert.Contains(r.Invalid, i => i.Entry == "10.0.0.0/16" && i.Reason.Contains("/20"));
        Assert.Contains(r.Invalid, i => i.Entry == "10.1.1");
        Assert.Contains(r.Invalid, i => i.Entry == "300.1.1.1");
        Assert.Contains(r.Invalid, i => i.Entry == "host!");
        Assert.Contains(r.Invalid, i => i.Entry == "192.168.1.50-10");
        Assert.DoesNotContain("10.0.0.0/16", IpTargetParser.ExpandTargets("10.0.0.0/16"));
    }

    [Fact]
    public void Capture_failures_map_to_plain_statuses()
    {
        Assert.Equal(DeviceCaptureResult.AuthFailed, BoundedLiveCapture.Classify(new UnauthorizedAccessException()));
        Assert.Equal(DeviceCaptureResult.Unreachable, BoundedLiveCapture.Classify(new TimeoutException()));
        Assert.Equal(DeviceCaptureResult.Unreachable, BoundedLiveCapture.Classify(new System.Net.Sockets.SocketException()));
        Assert.Equal(DeviceCaptureResult.Failed, BoundedLiveCapture.Classify(new InvalidDataException()));
    }

    sealed class PickyFactory(string goodUser) : ICommandSessionFactory
    {
        public readonly List<string> Attempts = [];
        public Task<ICommandSession> ConnectAsync(string host, DeviceCredentials c, ConnectionSettings settings, CancellationToken token = default)
        {
            lock (Attempts) Attempts.Add(host + ":" + c.Username);
            if (host == "192.0.2.9") throw new TimeoutException("No device prompt received before timeout.");
            if (c.Username != goodUser) throw new UnauthorizedAccessException("Device login did not reach an EXEC prompt.");
            return Task.FromResult<ICommandSession>(new Session(host));
        }
        sealed class Session(string host) : ICommandSession
        {
            public string Hostname => "SW-" + host.Replace('.', '-');
            public string Protocol => "Fake";
            public Task<string> ExecuteAsync(string c, CancellationToken token = default) => Task.FromResult("ok");
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task Live_capture_reports_each_device_and_reuses_the_working_login()
    {
        var d = TempDir();
        try
        {
            var f = new PickyFactory("second");
            var pool = new[] { new DeviceCredentials { Username = "first", Password = "x" }, new DeviceCredentials { Username = "second", Password = "y" } };
            var r = await new BoundedLiveCapture(f).RunAsync(["192.0.2.1", "192.0.2.2", "192.0.2.3", "192.0.2.9"], pool, d, new(Workers: 1, Traverse: false));

            Assert.Equal(3, r.Devices.Count(x => x.Status == DeviceCaptureResult.Captured));
            Assert.Equal(DeviceCaptureResult.Unreachable, Assert.Single(r.Devices, x => x.Ip == "192.0.2.9").Status);
            Assert.Equal("SW-192-0-2-1", r.Devices.First(x => x.Ip == "192.0.2.1").Hostname);
            // Only the first device should spend an attempt on the wrong login.
            Assert.Single(f.Attempts, a => a.EndsWith(":first") && !a.StartsWith("192.0.2.9"));
        }
        finally { Directory.Delete(d, true); }
    }
}
