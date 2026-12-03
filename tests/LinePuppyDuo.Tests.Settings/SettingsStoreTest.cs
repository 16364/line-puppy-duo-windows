using System;
using System.Collections.Generic;
using System.IO;
using LinePuppyDuo.Core.Chat;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Settings;
using Xunit;

namespace LinePuppyDuo.Tests.Settings;

/// <summary>
/// Guards the settings persistence layer.
/// </summary>
/// <remarks>
/// The Kotlin original has no unit test for
/// <c>SettingsDataStore</c> (it needs the Android DataStore), so these cases
/// cover the behaviour the Windows port has to keep: the defaults, the
/// clamping, the separation of the secret file and the change notification.
/// </remarks>
public class SettingsStoreTest
{
    [Fact]
    public void a_missing_file_yields_the_defaults()
    {
        using var directory = new TempDirectory();
        var store = new SettingsStore(directory.Path);

        var settings = store.Load();

        Assert.Equal(PuppyCharacter.Maltese, settings.SelectedCharacter);
        Assert.Equal(1.0f, settings.PetScale);
        Assert.Equal(1.0f, settings.PetAlpha);
        Assert.True(settings.AutonomousWalkEnabled);
        Assert.True(settings.MemoryEnabled);
        Assert.False(settings.ReminderEnabled);
        Assert.Equal(30, settings.ReminderIntervalMinutes);
        Assert.Equal("https://api.openai.com/v1", settings.BaseUrl);
        Assert.Equal("gpt-4o-mini", settings.ModelName);
        Assert.Equal(DefaultPersonas.MaltesePrompt, settings.MalteseSystemPrompt);
        Assert.Equal(DefaultPersonas.GoldenPrompt, settings.GoldenRetrieverSystemPrompt);
        Assert.Equal(string.Empty, settings.ApiKey);
    }

    [Fact]
    public void a_corrupted_file_yields_the_defaults_without_throwing()
    {
        using var directory = new TempDirectory();
        File.WriteAllText(directory.File("settings.json"), "{ this is not json");
        File.WriteAllText(directory.File("secret.json"), "]]] not json either");

        var store = new SettingsStore(directory.Path);

        var settings = store.Load();

        Assert.Equal(PuppyCharacter.Maltese, settings.SelectedCharacter);
        Assert.Equal(1.0f, settings.PetScale);
        Assert.Equal(string.Empty, settings.ApiKey);
    }

    [Fact]
    public void the_saved_values_survive_a_reload()
    {
        using var directory = new TempDirectory();
        var store = new SettingsStore(directory.Path, new PlainSecretProtector());

        store.SetCharacter(PuppyCharacter.GoldenRetriever);
        store.SetPetScale(1.25f);
        store.SetPetAlpha(0.8f);
        store.SetAutonomousWalkEnabled(false);
        store.SetMemoryEnabled(false);
        store.SetReminderEnabled(true);
        store.SetReminderInterval(45);
        store.SaveApiSettings(
            "https://api.deepseek.com/v1",
            "sk-test-1234567890",
            "deepseek-chat",
            "maltese prompt",
            "golden prompt");

        var reloaded = new SettingsStore(directory.Path, new PlainSecretProtector());
        var settings = reloaded.Load();

        Assert.Equal(PuppyCharacter.GoldenRetriever, settings.SelectedCharacter);
        Assert.Equal(1.25f, settings.PetScale);
        Assert.Equal(0.8f, settings.PetAlpha);
        Assert.False(settings.AutonomousWalkEnabled);
        Assert.False(settings.MemoryEnabled);
        Assert.True(settings.ReminderEnabled);
        Assert.Equal(45, settings.ReminderIntervalMinutes);
        Assert.Equal("https://api.deepseek.com/v1", settings.BaseUrl);
        Assert.Equal("deepseek-chat", settings.ModelName);
        Assert.Equal("maltese prompt", settings.MalteseSystemPrompt);
        Assert.Equal("golden prompt", settings.GoldenRetrieverSystemPrompt);
        Assert.Equal("sk-test-1234567890", settings.ApiKey);
    }

    [Fact]
    public void every_change_raises_the_changed_event_with_the_latest_value()
    {
        using var directory = new TempDirectory();
        var store = new SettingsStore(directory.Path, new PlainSecretProtector());
        var seen = new List<AppSettings>();
        store.Changed += settings => seen.Add(settings);

        store.SetCharacter(PuppyCharacter.GoldenRetriever);
        store.SetPetScale(0.75f);
        store.SetReminderInterval(15);
        store.SaveApiSettings(
            "https://api.deepseek.com/v1",
            "sk-test-1234567890",
            "deepseek-chat",
            "maltese prompt",
            "golden prompt");

        Assert.Equal(4, seen.Count);
        Assert.Equal(PuppyCharacter.GoldenRetriever, seen[0].SelectedCharacter);
        Assert.Equal(0.75f, seen[1].PetScale);
        Assert.Equal(15, seen[2].ReminderIntervalMinutes);
        Assert.Equal("sk-test-1234567890", seen[3].ApiKey);
        Assert.Equal(seen[3], store.Current);
    }

    [Fact]
    public void out_of_range_values_are_clamped()
    {
        using var directory = new TempDirectory();
        var store = new SettingsStore(directory.Path);

        store.SetPetScale(9.0f);
        store.SetPetAlpha(0.1f);
        store.SetReminderInterval(1);

        Assert.Equal(1.5f, store.Current.PetScale);
        Assert.Equal(0.3f, store.Current.PetAlpha);
        Assert.Equal(5, store.Current.ReminderIntervalMinutes);

        store.SetPetScale(0.1f);
        store.SetPetAlpha(2.0f);
        store.SetReminderInterval(1000);

        Assert.Equal(0.5f, store.Current.PetScale);
        Assert.Equal(1.0f, store.Current.PetAlpha);
        Assert.Equal(240, store.Current.ReminderIntervalMinutes);
    }

    [Fact]
    public void a_blank_prompt_falls_back_to_the_default()
    {
        using var directory = new TempDirectory();
        var store = new SettingsStore(directory.Path, new PlainSecretProtector());

        store.SaveApiSettings(
            "https://api.deepseek.com/v1",
            "sk-test-1234567890",
            "deepseek-chat",
            "   ",
            string.Empty);

        Assert.Equal(DefaultPersonas.MaltesePrompt, store.Current.MalteseSystemPrompt);
        Assert.Equal(DefaultPersonas.GoldenPrompt, store.Current.GoldenRetrieverSystemPrompt);
    }

    [Fact]
    public void the_api_key_is_stored_encrypted_in_the_separate_secret_file()
    {
        using var directory = new TempDirectory();
        var store = new SettingsStore(directory.Path, new PlainSecretProtector());

        store.SaveApiSettings(
            "https://api.deepseek.com/v1",
            "sk-test-1234567890",
            "deepseek-chat",
            "maltese prompt",
            "golden prompt");

        var settingsFile = File.ReadAllText(directory.File("settings.json"));
        var secretFile = File.ReadAllText(directory.File("secret.json"));

        Assert.DoesNotContain("sk-test-1234567890", settingsFile, StringComparison.Ordinal);
        Assert.DoesNotContain("sk-test-1234567890", secretFile, StringComparison.Ordinal);
        Assert.Contains("api_key_cipher", secretFile, StringComparison.Ordinal);
        Assert.False(File.Exists(directory.File("secret.json.tmp")));
        Assert.False(File.Exists(directory.File("settings.json.tmp")));
    }

    [Fact]
    public void the_legacy_api_key_is_migrated_once()
    {
        using var directory = new TempDirectory();
        File.WriteAllText(
            directory.File("settings.json"),
            "{ \"api_key\": \"sk-legacy-1234567890\", \"size_scale\": 1.25 }");

        var store = new SettingsStore(directory.Path, new PlainSecretProtector());
        store.MigrateLegacyApiKey(new PlainSecretProtector());

        var settingsFile = File.ReadAllText(directory.File("settings.json"));
        var secretFile = File.ReadAllText(directory.File("secret.json"));

        Assert.DoesNotContain("sk-legacy-1234567890", settingsFile, StringComparison.Ordinal);
        Assert.Contains("api_key_cipher", secretFile, StringComparison.Ordinal);
        Assert.Equal("sk-legacy-1234567890", store.Current.ApiKey);

        // The migration is a one-shot: a legacy key that shows up later is not
        // migrated a second time.
        File.WriteAllText(
            directory.File("settings.json"),
            "{ \"api_key\": \"sk-legacy-0987654321\" }");
        store.MigrateLegacyApiKey(new PlainSecretProtector());

        Assert.Contains(
            "sk-legacy-0987654321",
            File.ReadAllText(directory.File("settings.json")),
            StringComparison.Ordinal);
    }

    [Fact]
    public void the_legacy_api_key_is_kept_when_the_protector_fails()
    {
        using var directory = new TempDirectory();
        File.WriteAllText(
            directory.File("settings.json"),
            "{ \"api_key\": \"sk-legacy-1234567890\" }");

        var store = new SettingsStore(directory.Path);
        store.MigrateLegacyApiKey(NullSecretProtector.Instance);

        Assert.Contains(
            "sk-legacy-1234567890",
            File.ReadAllText(directory.File("settings.json")),
            StringComparison.Ordinal);
        Assert.Equal("sk-legacy-1234567890", store.Current.ApiKey);
    }

    [Fact]
    public void a_stored_value_outside_of_the_limits_is_clamped_on_load()
    {
        using var directory = new TempDirectory();
        File.WriteAllText(
            directory.File("settings.json"),
            "{ \"size_scale\": 42.0, \"alpha\": 0.01, \"reminder_interval_minutes\": 9999 }");

        var store = new SettingsStore(directory.Path);
        var settings = store.Load();

        Assert.Equal(1.5f, settings.PetScale);
        Assert.Equal(0.3f, settings.PetAlpha);
        Assert.Equal(240, settings.ReminderIntervalMinutes);
    }

    [Fact]
    public void an_unknown_character_falls_back_to_the_maltese_puppy()
    {
        using var directory = new TempDirectory();
        File.WriteAllText(directory.File("settings.json"), "{ \"character\": \"Poodle\" }");

        var store = new SettingsStore(directory.Path);

        Assert.Equal(PuppyCharacter.Maltese, store.Load().SelectedCharacter);
    }
}
