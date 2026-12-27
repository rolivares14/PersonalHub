using PersonalHub.Core;

namespace PersonalHub.App.Views;

/// <summary>A page that can show one particular record, such as a search result.</summary>
public interface IRecordPage
{
    void Open(IRecord record);
}
