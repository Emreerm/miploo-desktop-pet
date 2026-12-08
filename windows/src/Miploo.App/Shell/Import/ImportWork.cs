namespace Miploo.App.Shell.Import;

/// <summary>How the import window's models split a slow job: <c>background</c> (decoding, the pipeline, PNG encoding,
/// every library and store call) runs off the UI thread; <c>thenOnUi</c> runs on the UI thread afterwards with what
/// the background half threw (null when it returned). The Mac's models use <c>Task.detached</c> and come back to the
/// main actor (ImportModel.swift:199-204, PetLibraryModel.swift:294-301). Tests run the two halves by hand.</summary>
public interface IImportWork
{
    void Run(Action background, Action<Exception?> thenOnUi);
}

/// <summary>The app's <see cref="IImportWork"/>: the thread pool, then a post to the UI thread.</summary>
public sealed class BackgroundImportWork : IImportWork
{
    private readonly IUiThread _ui;

    public BackgroundImportWork(IUiThread ui)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
    }

    public void Run(Action background, Action<Exception?> thenOnUi)
    {
        ArgumentNullException.ThrowIfNull(background);
        ArgumentNullException.ThrowIfNull(thenOnUi);
        _ = Task.Run(() =>
        {
            Exception? failure = null;
            try
            {
                background();
            }
#pragma warning disable CA1031 // Every failure is the UI half's to report; none may be lost on the pool.
            catch (Exception error)
#pragma warning restore CA1031
            {
                failure = error;
            }
            _ui.Post(() => thenOnUi(failure));
        });
    }
}
