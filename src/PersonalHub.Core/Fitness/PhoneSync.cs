using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PersonalHub.Core.Fitness;

/// <summary>What the phone knows about one day. Weight is in kilograms.</summary>
public sealed record PhoneDay(DateOnly Date, int? Steps, decimal? Weight, bool Weights, bool Cardio)
{
    /// <summary>
    /// The phone's step count replaces the one here. A weight or workout logged by hand stays:
    /// the phone only fills in a missing weight and adds workouts.
    /// </summary>
    public FitnessDay MergeInto(FitnessDay day) => day with
    {
        Steps = Steps ?? day.Steps,
        Weight = day.Weight ?? Weight,
        Workout = FitnessDay.KindOf(day.HasWeights || Weights, day.HasCardio || Cardio),
    };

    public bool IsBelievable =>
        Steps is null or (>= 0 and <= 500_000) && Weight is null or (> 0 and < 1_000) && Date.Year is > 2000 and < 2200;
}

/// <summary>Sent is the phone's clock in milliseconds. An update that is not newer than the last one is refused.</summary>
public sealed record PhoneUpdate(long Sent, IReadOnlyList<PhoneDay> Days);

public sealed record PhoneReply(bool Ok, int StepGoal, int WorkoutsPerWeek);

/// <summary>The paired phone, kept next to the records. The key is what lets the phone in.</summary>
public sealed record PhoneLink(string Key)
{
    public long LastSent { get; init; }
    public DateTimeOffset? LastSync { get; init; }

    public static PhoneLink New() => new(Convert.ToBase64String(RandomNumberGenerator.GetBytes(PhoneSeal.KeySize)));

    [JsonIgnore]
    public byte[] KeyBytes => Convert.FromBase64String(Key);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PhoneUpdate))]
[JsonSerializable(typeof(PhoneReply))]
[JsonSerializable(typeof(PhoneLink))]
public sealed partial class PhoneJson : JsonSerializerContext;

/// <summary>
/// Everything between the phone and the PC is encrypted with the key from the QR code:
/// a 12-byte nonce, the AES-GCM ciphertext, and its 16-byte tag.
/// </summary>
public static class PhoneSeal
{
    public const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static byte[] Request => "personalhub-1-request"u8.ToArray();

    /// <summary>Ties a reply to the update it answers.</summary>
    public static byte[] ReplyTo(ReadOnlySpan<byte> sealedRequest) => [.. "personalhub-1-reply"u8, .. sealedRequest[..NonceSize]];

    public static byte[] Close(byte[] key, byte[] text, byte[] purpose)
    {
        var message = new byte[NonceSize + text.Length + TagSize];
        RandomNumberGenerator.Fill(message.AsSpan(0, NonceSize));
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(message.AsSpan(0, NonceSize), text, message.AsSpan(NonceSize, text.Length), message.AsSpan(NonceSize + text.Length), purpose);
        return message;
    }

    /// <summary>Throws a CryptographicException when the key or the contents are wrong.</summary>
    public static byte[] Open(byte[] key, byte[] message, byte[] purpose)
    {
        if (message.Length < NonceSize + TagSize) throw new CryptographicException("The message is too short.");
        var text = new byte[message.Length - NonceSize - TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(message.AsSpan(0, NonceSize), message.AsSpan(NonceSize, text.Length), message.AsSpan(NonceSize + text.Length), text, purpose);
        return text;
    }

    /// <summary>Lets the phone find its own PC on the network without showing the key.</summary>
    public static byte[] Name(byte[] key) => HMACSHA256.HashData(key, "personalhub-1-find"u8)[..16];

    public static byte[] Length(int length)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, length);
        return bytes;
    }
}
