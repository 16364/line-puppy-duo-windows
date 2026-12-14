using System.IO;
using LinePuppyDuo.App;
using LinePuppyDuo.App.ViewModels;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Settings;
using Xunit;

namespace LinePuppyDuo.Tests.App;

/// <summary>
/// The control panel and the desktop pet must never drift apart.
/// </summary>
/// <remarks>
/// <para>
/// The pet can be started and stopped from the panel, from the tray and from
/// the command line. The panel used to keep its own copy of "is the pet
/// running", and that copy went stale whenever the pet was changed from
/// somewhere else. A stale copy was not cosmetic: the panel's start button
/// reads that flag through its command's CanExecute, so the button refused
/// to do anything and the pet never came back - the "无法启动桌宠" of the
/// 2.0.0 release.
/// </para>
/// <para>
/// These tests drive the panel against a fake pet, so they can put the pet
/// into the exact states that used to break it.
/// </para>
/// </remarks>
public sealed class PetRunStateTest
{
    [Fact]
    public void TheStartButtonIsNeverADeadEnd()
    {
        var (viewModel, pet) = CreatePanel();

        // Stopped: the button has to be usable.
        Assert.True(viewModel.PetTab.StartCommand.CanExecute(null));

        viewModel.PetTab.StartCommand.Execute(null);
        Assert.True(pet.IsRunning);

        // Running: still usable, and still harmless - the command reports
        // that the pet is already there instead of doing nothing quietly.
        Assert.True(viewModel.PetTab.StartCommand.CanExecute(null));
        viewModel.PetTab.StartCommand.Execute(null);
        Assert.Equal(2, pet.StartCount);
        Assert.True(viewModel.IsPetRunning);
    }

    [Fact]
    public void APetStoppedBehindThePanelsBackIsPickedUp()
    {
        var (viewModel, pet) = CreatePanel();

        viewModel.PetTab.StartCommand.Execute(null);
        Assert.True(viewModel.IsPetRunning);
        Assert.Equal("桌宠正在陪伴你", viewModel.PetTab.RunStateText);

        // The tray stops the pet: the panel knows nothing about it yet.
        pet.StopBehindThePanelsBack();
        viewModel.SyncPetState();

        Assert.False(viewModel.IsPetRunning);
        Assert.False(viewModel.PetTab.IsRunning);
        Assert.Equal("桌宠已收起", viewModel.PetTab.RunStateText);
        Assert.Contains("桌宠未启动", viewModel.StatusText);

        // And the button has to work again right away.
        Assert.True(viewModel.PetTab.StartCommand.CanExecute(null));
        viewModel.PetTab.StartCommand.Execute(null);
        Assert.Equal(2, pet.StartCount);
        Assert.True(viewModel.IsPetRunning);
        Assert.True(viewModel.PetTab.IsRunning);
    }

    [Fact]
    public void ThePetTabFlagFollowsThePanelFlag()
    {
        var (viewModel, pet) = CreatePanel();

        viewModel.PetTab.StartCommand.Execute(null);
        Assert.True(viewModel.PetTab.IsRunning);
        Assert.Equal("桌宠正在陪伴你", viewModel.PetTab.RunStateText);

        viewModel.PetTab.StopCommand.Execute(null);
        Assert.False(viewModel.PetTab.IsRunning);
        Assert.Equal("桌宠已收起", viewModel.PetTab.RunStateText);
        Assert.Contains("桌宠未启动", viewModel.StatusText);
    }

    [Fact]
    public void TheStatusLineFollowsThePet()
    {
        var (viewModel, pet) = CreatePanel();

        Assert.Contains("桌宠未启动", viewModel.StatusText);

        viewModel.PetTab.StartCommand.Execute(null);
        Assert.Contains("桌宠运行中", viewModel.StatusText);

        pet.StopBehindThePanelsBack();
        viewModel.SyncPetState();
        Assert.Contains("桌宠未启动", viewModel.StatusText);
    }

    /// <summary>Creates a panel with a fake pet and a throw-away settings folder.</summary>
    private static (MainViewModel ViewModel, FakePet Pet) CreatePanel()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "line-puppy-duo-tests",
            Guid.NewGuid().ToString("N"));

        var store = new SettingsStore(directory);
        var pet = new FakePet();
        var viewModel = new MainViewModel(
            dispatcher: null,
            settings: store,
            pet: pet,
            artwork: new CharacterArtwork(null, null));

        return (viewModel, pet);
    }

    /// <summary>
    /// A pet that the test can put into any state.
    /// </summary>
    private sealed class FakePet : IPetOverlay
    {
        public bool IsRunning { get; private set; }

        public PuppyCharacter Character { get; set; } = PuppyCharacter.Maltese;

        public PuppyState State { get; private set; } = PuppyState.Idle;

        public bool Use3DArtwork { get; set; } = true;

        public float SizeScale { get; set; } = 1f;

        public float Opacity { get; set; } = 1f;

        /// <summary>How often a start was asked for.</summary>
        public int StartCount { get; private set; }

        public event Action<string>? Notice;

        public PetStartOutcome Start()
        {
            StartCount++;

            if (IsRunning)
            {
                return PetStartOutcome.AlreadyRunning;
            }

            IsRunning = true;
            return PetStartOutcome.Started;
        }

        public void Stop() => IsRunning = false;

        /// <summary>Stops the pet without telling the panel - the tray's way.</summary>
        public void StopBehindThePanelsBack() => IsRunning = false;

        public void SetCharacter(PuppyCharacter character) => Character = character;

        public void SwitchCharacter() => Character = PuppyCharacterInfo.Other(Character);

        public void SwitchTo(PuppyCharacter character) => Character = character;

        public void Preview(PuppyState state)
        {
            State = state;
            Notice?.Invoke($"preview {state}");
        }
    }
}
