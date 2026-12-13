using clipper.Data;
using clipper.Models;
using clipper.Services;

namespace clipper.ViewModels;

// This editor owns the draft connection. Its only network operations are catalog reads
// and explicit connection tests. Neither may apply a response to a newer draft.
public sealed class ConnectionViewModel : ObservableObject, IDisposable
{
    private readonly LlmSettings draft;
    private readonly ModelCatalog catalog;
    private readonly IModelSource source;
    private readonly ITextGenerator generator;
    private CancellationTokenSource? refresh;
    private CancellationTokenSource? test;
    private bool loaded, disposed, updatingModels;
    private string status = "", modelsStatus = BuiltIn;
    private const string BuiltIn = "Встроенный список моделей. Подключите ключ для загрузки из API.";

    public ConnectionViewModel(LlmSettings draft, ModelCatalog catalog, IModelSource source, ITextGenerator generator)
    {
        this.draft = draft;
        this.catalog = catalog;
        this.source = source;
        this.generator = generator;
        Models = Info.Models;
        Refresh = new Command(async () => await RefreshAsync(), () => !draft.ProviderConfirmationRequired && !string.IsNullOrWhiteSpace(ApiKey));
        Recommend = new Command(() => Model = Info.Recommended);
        RemoveKey = new Command(() =>
        {
            ApiKey = "";
            Status = "Ключ будет удалён после сохранения настроек.";
        });
    }

    public Command Refresh { get; }
    public Command Recommend { get; }
    public Command RemoveKey { get; }
    public IReadOnlyList<string> Providers => catalog.Ids;
    public ProviderInfo Info => catalog[draft.Provider];
    public string Recommendation => $"Рекомендуется {Info.Recommended} — компактная модель для быстрых коротких реплик.";
    public string Status { get => status; set => Set(ref status, value); }
    public string ModelsStatus { get => modelsStatus; private set => Set(ref modelsStatus, value); }
    public IReadOnlyList<string> Models { get; private set; }
    public bool CanTest => test == null;

    public string Provider
    {
        get => draft.ProviderConfirmationRequired ? "" : draft.Provider;
        set
        {
            if (value == Provider || !Providers.Contains(value)) return;
            draft.ProviderConfirmationRequired = false;
            draft.Provider = value;
            Notify();
            Notify(nameof(Info));
            Notify(nameof(Recommendation));
            Notify(nameof(ApiKey));
            Notify(nameof(Workspace));
            CredentialsChanged(immediate: true);
        }
    }

    public string ApiKey
    {
        get => draft.ActiveProvider.ApiKey;
        set
        {
            if (value == ApiKey) return;
            draft.ActiveProvider.ApiKey = value;
            Notify();
            CredentialsChanged();
        }
    }

    public string Workspace
    {
        get => draft.ActiveProvider.WorkspaceId;
        set
        {
            if (value == Workspace) return;
            draft.ActiveProvider.WorkspaceId = value;
            Notify();
            CredentialsChanged();
        }
    }

    public string Model
    {
        get => draft.ActiveProvider.Model;
        set
        {
            if (updatingModels || value == Model) return;
            draft.ActiveProvider.Model = value;
            test?.Cancel();
            Status = "";
            Notify();
        }
    }

    private void ReplaceModels(IReadOnlyList<string> list)
    {
        // Editable ComboBox clears Text when ItemsSource changes. Preserve a custom ID.
        updatingModels = true;
        try
        {
            Models = list;
            Notify(nameof(Models));
            Notify(nameof(Model));
        }
        finally { updatingModels = false; }
    }

    private void CredentialsChanged(bool immediate = false)
    {
        test?.Cancel();
        Status = "";
        Refresh.Refresh();
        _ = RefreshAsync(debounce: !immediate, allowNetwork: loaded);
    }

    public Task StartAsync()
    {
        loaded = true;
        return RefreshAsync();
    }

    private LlmSettings Snapshot()
    {
        var copy = draft.Copy();
        copy.ActiveProvider.ApiKey = ApiKey.Trim();
        copy.ActiveProvider.WorkspaceId = Workspace.Trim();
        copy.ActiveProvider.Model = Model.Trim();
        return copy;
    }

    private void ApplyWorkspace(LlmSettings snapshot)
    {
        if (!Info.SupportsWorkspace || !string.IsNullOrWhiteSpace(Workspace)
            || string.IsNullOrWhiteSpace(snapshot.ActiveProvider.WorkspaceId)) return;
        draft.ActiveProvider.WorkspaceId = snapshot.ActiveProvider.WorkspaceId;
        Notify(nameof(Workspace));
    }

    public async Task RefreshAsync(bool debounce = false, bool allowNetwork = true)
    {
        if (disposed) return;
        refresh?.Cancel();
        ReplaceModels(Info.Models);
        if (draft.ProviderConfirmationRequired)
        {
            ModelsStatus = "Прежний провайдер недоступен. Выберите провайдера заново. Отправка контекста отключена.";
            return;
        }
        ModelsStatus = BuiltIn;
        if (!allowNetwork || string.IsNullOrWhiteSpace(ApiKey)) return;
        using var request = new CancellationTokenSource();
        refresh = request;
        try
        {
            if (debounce) await Task.Delay(700, request.Token);
            var snapshot = Snapshot();
            ModelsStatus = "Загрузка моделей…";
            var ids = await source.ListModelsAsync(snapshot, request.Token);
            if (request.IsCancellationRequested) return;
            ReplaceModels(Info.Models.Concat(ids).Distinct(StringComparer.Ordinal).ToArray());
            ApplyWorkspace(snapshot);
            ModelsStatus = ids.Length > 0
                ? $"Из API загружено моделей: {ids.Length}. Встроенный список сохранён."
                : "API не вернул подходящих текстовых моделей. Используется встроенный список.";
        }
        catch (OperationCanceledException) { }
        catch (LlmException ex)
        {
            if (!request.IsCancellationRequested) ModelsStatus = ex.Message + " Используется встроенный список моделей.";
        }
        finally { if (refresh == request) refresh = null; }
    }

    public async Task TestAsync()
    {
        if (disposed || !CanTest || draft.ProviderConfirmationRequired) return;
        using var request = new CancellationTokenSource();
        test = request;
        Notify(nameof(CanTest));
        Status = "Проверка подключения…";
        try
        {
            var snapshot = Snapshot();
            var prompt = PromptLibrary.Build(snapshot, SpeechEvent.Greeting);
            var answer = await generator.GenerateAsync(snapshot, prompt.System, prompt.User, request.Token);
            if (request.IsCancellationRequested) return;
            ApplyWorkspace(snapshot);
            Status = "Подключение работает: " + answer;
            _ = RefreshAsync();
        }
        catch (OperationCanceledException) { }
        catch (LlmException ex) { if (!request.IsCancellationRequested) Status = ex.Message; }
        finally
        {
            test = null;
            Notify(nameof(CanTest));
        }
    }

    public void Dispose()
    {
        disposed = true;
        refresh?.Cancel();
        test?.Cancel();
    }
}
