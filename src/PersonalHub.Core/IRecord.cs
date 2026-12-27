namespace PersonalHub.Core;

/// <summary>Anything that is saved in the database under its own ID.</summary>
public interface IRecord
{
    Guid Id { get; }
}
