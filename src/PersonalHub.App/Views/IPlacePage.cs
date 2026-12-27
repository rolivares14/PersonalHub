namespace PersonalHub.App.Views;

/// <summary>A page with selections that going back can return to.</summary>
public interface IPlacePage
{
    /// <summary>What is selected now. Two equal places look the same to the user.</summary>
    object Place { get; }

    /// <summary>Selects what was selected then, as far as it still exists.</summary>
    void GoTo(object place);
}
