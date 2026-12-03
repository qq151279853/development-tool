using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DevHub.App.ViewModels;

public abstract class ViewModelBase : ObservableObject;

public interface IShell
{
    void Notify(string message, bool isError = false);

    Task<int> AskAsync(string title, string message, params string[] options);
}

public sealed class DialogRequest
{
    public required string Title { get; init; }

    public required string Message { get; init; }

    public required IReadOnlyList<DialogOption> Options { get; init; }

    public TaskCompletionSource<int> Completion { get; } = new();
}

public sealed class DialogOption(string label, bool isPrimary, Action onChoose)
{
    public string Label { get; } = label;

    public bool IsPrimary { get; } = isPrimary;

    public IRelayCommand ChooseCommand { get; } = new RelayCommand(onChoose);
}
