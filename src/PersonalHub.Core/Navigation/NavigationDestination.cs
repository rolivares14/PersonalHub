namespace PersonalHub.Core.Navigation;

public enum NavigationGroup
{
    Main,
    Workspace,
}

/// <summary>One page the shell can open. Glyph is a Segoe Fluent Icons character.</summary>
public sealed record NavigationDestination(
    string Key,
    string Title,
    string Description,
    string Glyph,
    NavigationGroup Group,
    string EmptyTitle,
    string EmptyMessage);
