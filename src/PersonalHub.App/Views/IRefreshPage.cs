namespace PersonalHub.App.Views;

/// <summary>A page that can show records that changed while it was open, such as an update from the phone.</summary>
public interface IRefreshPage
{
    void Refresh();
}
