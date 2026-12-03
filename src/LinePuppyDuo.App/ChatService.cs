using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Net;
using LinePuppyDuo.Core.Settings;
using LinePuppyDuo.Platform.Windows;

namespace LinePuppyDuo.App;

/// <summary>
/// Adapts the synchronous <see cref="ChatHistoryStore"/> to the asynchronous
/// <see cref="IChatHistoryStore"/> contract the chat layer expects.
/// </summary>
/// <remarks>
/// The Kotlin original stores the history in a DataStore, which is
/// asynchronous by nature. The Windows port writes a plain file, so the two
/// do not match; this adapter keeps the file IO off the caller's thread
/// instead of blocking the UI.
/// </remarks>
internal sealed class ChatHistoryStoreAdapter : IChatHistoryStore
{
    private readonly ChatHistoryStore _store;

    public ChatHistoryStoreAdapter(ChatHistoryStore store) =>
        _store = store ?? throw new ArgumentNullException(nameof(store));

    public Task<IReadOnlyList<ChatMessage>> LoadAsync(CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<ChatMessage>>(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return _store.Load();
            },
            cancellationToken);

    public Task AppendAllAsync(IReadOnlyList<ChatMessage> messages, CancellationToken cancellationToken = default) =>
        Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                _store.AppendAll(messages);
            },
            cancellationToken);

    public Task ClearAsync(CancellationToken cancellationToken = default) =>
        Task.Run(
            () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                _store.Clear();
            },
            cancellationToken);
}

/// <summary>
/// Feeds the chat layer with the live power state.
/// </summary>
/// <remarks>
/// The Android original injects <c>BatteryManager.BATTERY_PROPERTY_CAPACITY</c>
/// so the persona can say "your phone is at 42%". The Windows equivalent reads
/// the machine's power status; a desktop without a battery reports 100.
/// </remarks>
internal static class PowerLevelProvider
{
    public static int Read()
    {
        try
        {
            var status = PowerMonitor.Read();
            return status.HasBattery ? status.BatteryPercent : 100;
        }
        catch
        {
            return 100;
        }
    }
}

/// <summary>
/// Feeds the chat layer with the live settings.
/// </summary>
/// <remarks>
/// The Android original hands a <c>StateFlow&lt;AppSettings&gt;</c> to the
/// repository, which reads the API configuration and the memory flag from it.
/// This adapter exposes the same two pieces through the small
/// <see cref="IChatSettings"/> contract, so the core stays free of the
/// settings store.
/// </remarks>
internal sealed class SettingsChatSettings : IChatSettings
{
    private readonly SettingsStore _store;

    public SettingsChatSettings(SettingsStore store) =>
        _store = store ?? throw new ArgumentNullException(nameof(store));

    public bool MemoryEnabled => _store.Current.MemoryEnabled;

    public ApiConfig ToApiConfig() => _store.Current.ToApiConfig();
}

/// <summary>
/// Shows the chat on the desktop pet.
/// </summary>
/// <remarks>
/// This is the adapter between the platform-independent
/// <see cref="IChatPresenter"/> contract and the pet's bubble and animator.
/// </remarks>
internal sealed class PetChatPresenter : IChatPresenter
{
    private readonly DesktopPet _pet;

    public PetChatPresenter(DesktopPet pet) =>
        _pet = pet ?? throw new ArgumentNullException(nameof(pet));

    public void ShowText(string text, bool streaming) => _pet.Say(text, streaming);

    public void PlayState(PuppyState state) => _pet.Preview(state);
}
