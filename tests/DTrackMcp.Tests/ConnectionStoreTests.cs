using DTrackMcp.Core;
using DTrackMcp.Core.Connections;

namespace DTrackMcp.Tests;

public sealed class ConnectionStoreTests : IDisposable
{
    private readonly TempDir _dir = new();

    private ConnectionStore Store() => new(_dir.AppPaths, new FakeProtector());

    [Fact]
    public void Api_key_is_stored_encrypted_and_never_in_connections_json()
    {
        var store = Store();
        var i = new Connection { Name = "PROD", Url = Fake.Url + "/" };
        store.Save(i, Fake.ApiKey);

        Assert.Equal(Fake.ApiKey, store.GetApiKey(store.Find("prod")!));
        Assert.DoesNotContain(Fake.ApiKey, File.ReadAllText(_dir.AppPaths.ConnectionsFile));
        var blob = File.ReadAllBytes(_dir.AppPaths.SecretFile(i.Id));
        Assert.DoesNotContain(Fake.ApiKey, System.Text.Encoding.UTF8.GetString(blob));
        Assert.Equal(Fake.Url, store.Find(null)!.Url);
    }

    [Fact]
    public void Plain_http_needs_explicit_confirmation()
    {
        var store = Store();
        var ex = Assert.Throws<ConfigurationException>(() => store.Save(new Connection { Name = "TEST", Url = "http://dtrack.example.local" }, null));
        Assert.Contains("--allow-http", ex.Message);
        store.Save(new Connection { Name = "TEST", Url = "http://dtrack.example.local", AllowHttp = true }, null);
    }

    [Fact]
    public void Missing_key_says_what_to_do()
    {
        var store = Store();
        store.Save(new Connection { Name = "PROD", Url = Fake.Url }, null);
        var ex = Assert.Throws<SecretUnreadableException>(() => store.GetApiKey(store.Find("PROD")!));
        Assert.Contains("PROD", ex.Message);
        Assert.Contains("set-key", ex.Message);
    }

    [Fact]
    public void Environment_key_is_used_when_nothing_is_stored()
    {
        var store = Store();
        store.Save(new Connection { Name = "CI-1", Url = Fake.Url }, null);
        var connection = store.Find("CI-1")!;
        Assert.Equal("DTRACKMCP_KEY_CI_1", ConnectionStore.KeyVariable(connection));
        Environment.SetEnvironmentVariable("DTRACKMCP_KEY_CI_1", Fake.ApiKey);
        try
        {
            Assert.True(store.HasApiKey(connection));
            Assert.Equal(Fake.ApiKey, store.GetApiKey(connection));
        }
        finally
        {
            Environment.SetEnvironmentVariable("DTRACKMCP_KEY_CI_1", null);
        }
    }

    [Fact]
    public void Only_one_default_and_single_connection_is_implicit_default()
    {
        var store = Store();
        store.Save(new Connection { Name = "A", Url = Fake.Url }, null);
        Assert.Equal("A", store.Find(null)!.Name);
        store.Save(new Connection { Name = "B", Url = Fake.Url, IsDefault = true }, null);
        store.Save(new Connection { Name = "C", Url = Fake.Url, IsDefault = true }, null);
        Assert.Equal("C", store.Find(null)!.Name);
        Assert.Single(store.GetAll(), i => i.IsDefault);
        Assert.Throws<ConfigurationException>(() => store.Save(new Connection { Name = "c", Url = Fake.Url }, null));
    }

    [Fact]
    public void Remove_deletes_the_key()
    {
        var store = Store();
        var i = new Connection { Name = "PROD", Url = Fake.Url };
        store.Save(i, Fake.ApiKey);
        Assert.True(store.Remove("prod"));
        Assert.False(File.Exists(_dir.AppPaths.SecretFile(i.Id)));
    }

    [Fact]
    public void Scrubber_removes_api_keys_and_auth_headers()
    {
        var text = $"failed with {Fake.ApiKey}, X-Api-Key: abc123secretvalue and Authorization: Bearer c3F1XzAxMjM0NTY3ODk=";
        var clean = SecretScrubber.Scrub(text, null);
        Assert.DoesNotContain(Fake.ApiKey, clean);
        Assert.DoesNotContain("abc123secretvalue", clean);
        Assert.DoesNotContain("c3F1XzAxMjM0NTY3ODk=", clean);
        Assert.Equal("key mykey9 here", SecretScrubber.Scrub("key mykey9 here", null));
        Assert.DoesNotContain("plainsecret", SecretScrubber.Scrub("x plainsecret y", "plainsecret"));
    }

    public void Dispose() => _dir.Dispose();
}
