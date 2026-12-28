using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using PersonalHub.Core.Fitness;
using PersonalHub.Data;

namespace PersonalHub.Tests.Unit;

public sealed class PhoneSyncTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 28);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"PersonalHub-test-{Guid.NewGuid():N}");
    private readonly HubStore _store;
    private readonly PhoneListener _listener;

    public PhoneSyncTests()
    {
        _store = HubStore.OpenFolder(_folder);
        _listener = new(_folder, _store);
    }

    public void Dispose()
    {
        _listener.Dispose();
        _store.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public void Phone_steps_win_but_what_was_logged_by_hand_stays()
    {
        var mine = new FitnessDay(Guid.NewGuid(), Day) { Steps = 100, Weight = 80m, Workout = WorkoutKind.Weights };
        Assert.Equal(mine with { Steps = 9_000, Workout = WorkoutKind.Both }, new PhoneDay(Day, 9_000, 81m, false, true).MergeInto(mine));
        Assert.Equal(mine, new PhoneDay(Day, null, null, false, false).MergeInto(mine));
    }

    [Fact]
    public async Task An_update_arrives_over_the_network_once()
    {
        var key = _listener.Pair(port: 0).KeyBytes;
        var update = new PhoneUpdate(1_000, [new(Day, 8_123, 82.5m, true, false), new(Day.AddDays(-1), -5, null, false, false)]);
        Assert.True((await SendAsync(key, update))!.Ok);
        var saved = Assert.Single(_store.Fitness().Days);
        Assert.Equal((8_123, 82.5m, WorkoutKind.Weights), (saved.Steps, saved.Weight, saved.Workout));

        Assert.False((await SendAsync(key, update with { Days = [new(Day, 1, null, false, false)] }))!.Ok);
        Assert.Null(await SendAsync(RandomNumberGenerator.GetBytes(32), update with { Sent = 2_000 }));
        Assert.Equal(8_123, Assert.Single(_store.Fitness().Days).Steps);
    }

    [Fact]
    public async Task The_phone_can_ask_where_the_pc_is()
    {
        var name = PhoneSeal.Name(_listener.Pair(port: 0).KeyBytes);
        using var phone = new UdpClient(0, AddressFamily.InterNetwork);
        await phone.SendAsync(name, new IPEndPoint(IPAddress.Loopback, _listener.Port));
        using var limit = new CancellationTokenSource(5_000);
        Assert.Equal(name, (await phone.ReceiveAsync(limit.Token)).Buffer);
    }

    [Fact]
    public void A_pairing_survives_a_restart_until_it_is_removed()
    {
        var key = _listener.Pair(port: 0).Key;
        using (var again = new PhoneListener(_folder, _store))
        {
            again.Resume(port: 0);
            Assert.Equal(key, again.Link?.Key);
        }

        _listener.Forget();
        Assert.False(File.Exists(Path.Combine(_folder, "phone.json")));
    }

    /// <summary>Keeps the phone app honest: its own test opens this same message.</summary>
    [Fact]
    public void The_message_format_is_fixed()
    {
        var key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        Assert.Equal(PhoneSamples.Name, Convert.ToHexString(PhoneSeal.Name(key)));
        Assert.Equal("hello"u8.ToArray(), PhoneSeal.Open(key, Convert.FromHexString(PhoneSamples.Hello), PhoneSeal.Request));
    }

    private async Task<PhoneReply?> SendAsync(byte[] key, PhoneUpdate update)
    {
        using var phone = new TcpClient();
        await phone.ConnectAsync(IPAddress.Loopback, _listener.Port);
        var stream = phone.GetStream();
        var message = PhoneSeal.Close(key, JsonSerializer.SerializeToUtf8Bytes(update, PhoneJson.Default.PhoneUpdate), PhoneSeal.Request);
        await stream.WriteAsync((byte[])[.. PhoneSeal.Length(message.Length), .. message]);
        var size = new byte[4];
        if (await stream.ReadAtLeastAsync(size, 4, throwOnEndOfStream: false) < 4) return null;
        var reply = new byte[BinaryPrimitives.ReadInt32BigEndian(size)];
        await stream.ReadExactlyAsync(reply);
        return JsonSerializer.Deserialize(PhoneSeal.Open(key, reply, PhoneSeal.ReplyTo(message)), PhoneJson.Default.PhoneReply);
    }
}
