using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using PersonalHub.Core.Fitness;

namespace PersonalHub.Data;

/// <summary>
/// Receives fitness updates from the paired phone over the local network. Without a pairing nothing listens.
/// One port is used twice: UDP answers "where are you", TCP takes the update.
/// </summary>
public sealed class PhoneListener(string folder, HubStore store) : IDisposable
{
    public const int UsualPort = 47815;
    private const int LargestMessage = 1_000_000;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly string _file = Path.Combine(folder, "phone.json");
    private readonly Lock _saving = new();
    private readonly SemaphoreSlim _visitors = new(4);
    private CancellationTokenSource? _running;

    /// <summary>Raised on a background thread after an update was saved.</summary>
    public event EventHandler? Updated;

    public PhoneLink? Link { get; private set; }

    public int Port { get; private set; }

    /// <summary>Why updates cannot arrive, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>Starts listening if a phone was paired before.</summary>
    public void Resume(int port = UsualPort)
    {
        try
        {
            if (!File.Exists(_file)) return;
            Link = JsonSerializer.Deserialize(File.ReadAllText(_file), PhoneJson.Default.PhoneLink);
            if (Link?.KeyBytes.Length == PhoneSeal.KeySize) Listen(port);
            else Forget();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException)
        {
            Link = null;
            Problem = ex.Message;
        }
    }

    /// <summary>Makes a new key, which shuts out any phone paired before.</summary>
    public PhoneLink Pair(int port = UsualPort)
    {
        Stop();
        Keep(PhoneLink.New());
        Listen(port);
        return Link!;
    }

    public void Forget()
    {
        Stop();
        lock (_saving)
        {
            Link = null;
            File.Delete(_file);
        }
    }

    /// <summary>What the QR code says: the key, the port, and where this PC is right now.</summary>
    public string PairingCode() =>
        $"personalhub://pair?k={Link!.Key.Replace('+', '-').Replace('/', '_').TrimEnd('=')}&p={Port}&h={string.Join(',', Addresses())}";

    /// <summary>This PC's home network addresses, leaving out virtual adapters, which have no gateway.</summary>
    private static IEnumerable<IPAddress> Addresses() =>
        from adapter in NetworkInterface.GetAllNetworkInterfaces()
        where adapter.OperationalStatus == OperationalStatus.Up
        let ip = adapter.GetIPProperties()
        where ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
        from address in ip.UnicastAddresses
        where address.Address.AddressFamily == AddressFamily.InterNetwork
        select address.Address;

    private void Keep(PhoneLink link)
    {
        lock (_saving)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(link, PhoneJson.Default.PhoneLink));
            File.Move(_file + ".tmp", _file, overwrite: true);
            Link = link;
        }
    }

    private void Listen(int port)
    {
        Problem = null;
        var tcp = new TcpListener(IPAddress.Any, port);
        try
        {
            tcp.Start();
            Port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            var udp = new UdpClient(new IPEndPoint(IPAddress.Any, Port));
            _running = new();
            _ = AcceptAsync(tcp, _running.Token);
            _ = AnswerAsync(udp, Link!.KeyBytes, _running.Token);
        }
        catch (SocketException ex)
        {
            tcp.Dispose();
            Problem = ex.Message;
        }
    }

    private void Stop()
    {
        _running?.Cancel();
        _running = null;
    }

    private static async Task AnswerAsync(UdpClient udp, byte[] key, CancellationToken stop)
    {
        using var closing = udp;
        var name = PhoneSeal.Name(key);
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var question = await udp.ReceiveAsync(stop);
                if (CryptographicOperations.FixedTimeEquals(question.Buffer, name)) await udp.SendAsync(name, question.RemoteEndPoint, stop);
            }
            catch (SocketException)
            {
                // Windows reports a phone that left before the answer arrived. The next question is unaffected.
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task AcceptAsync(TcpListener tcp, CancellationToken stop)
    {
        using var closing = tcp;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await _visitors.WaitAsync(stop);
                var visitor = await tcp.AcceptTcpClientAsync(stop);
                _ = ServeAsync(visitor, stop);
            }
            catch (SocketException)
            {
                _visitors.Release();
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ServeAsync(TcpClient visitor, CancellationToken stop)
    {
        try
        {
            using var closing = visitor;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(Patience);
            var stream = visitor.GetStream();
            var size = new byte[4];
            await stream.ReadExactlyAsync(size, limit.Token);
            var length = BinaryPrimitives.ReadInt32BigEndian(size);
            if (length is < 0 or > LargestMessage) return;
            var request = new byte[length];
            await stream.ReadExactlyAsync(request, limit.Token);

            if (Link?.KeyBytes is not { } key) return;
            var update = JsonSerializer.Deserialize(PhoneSeal.Open(key, request, PhoneSeal.Request), PhoneJson.Default.PhoneUpdate);
            if (update is null) return;
            var taken = Take(update);
            var plan = store.Fitness().Plan;
            var reply = JsonSerializer.SerializeToUtf8Bytes(new PhoneReply(taken, plan.StepGoal, plan.WorkoutsPerWeek), PhoneJson.Default.PhoneReply);
            var message = PhoneSeal.Close(key, reply, PhoneSeal.ReplyTo(request));
            await stream.WriteAsync((byte[])[.. PhoneSeal.Length(message.Length), .. message], limit.Token);
            if (taken) Updated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or CryptographicException or JsonException or ObjectDisposedException)
        {
            // Not our phone, or it lost the connection. The phone tries again by itself.
        }
        catch (Exception ex)
        {
            Problem = (ex.InnerException ?? ex).Message;
        }
        finally
        {
            _visitors.Release();
        }
    }

    /// <summary>Saves an update. False when it is not newer than the last one, such as a copy sent again by someone else.</summary>
    public bool Take(PhoneUpdate update)
    {
        lock (_saving)
        {
            if (Link is not { } link || update.Sent <= link.LastSent) return false;
            var known = store.Fitness().Days.ToDictionary(d => d.Date);
            var changed = new List<FitnessDay>();
            foreach (var day in update.Days.Where(d => d.IsBelievable).DistinctBy(d => d.Date))
            {
                var before = known.GetValueOrDefault(day.Date) ?? new(Guid.CreateVersion7(), day.Date);
                var after = day.MergeInto(before);
                if (after != before) changed.Add(after);
            }

            if (changed.Count > 0) store.Save([.. changed]);
            Keep(link with { LastSent = update.Sent, LastSync = DateTimeOffset.Now });
            return true;
        }
    }

    public void Dispose() => Stop();
}
