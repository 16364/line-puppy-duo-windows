using System.Collections.ObjectModel;
using LinePuppyDuo.Core.Model;
using LinePuppyDuo.Core.Settings;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// The「桌宠」tab: the two character cards, the run control, the size/opacity
/// sliders and the 13-cell action preview.
/// </summary>
/// <remarks>
/// Ported from the Kotlin <c>PetTab</c> composable and the matching part of
/// <c>MainViewModel.kt</c>. Every command goes through the owning
/// <see cref="MainViewModel"/>, which is the only place that talks to
/// <see cref="SettingsStore"/> and the overlay.
/// </remarks>
public sealed class PetTabViewModel : ObservableObject
{
    private readonly MainViewModel _owner;

    private bool _isRunning;
    private PuppyCharacter _selectedCharacter = PuppyCharacter.Maltese;
    private string _currentAction = "待机";
    private double _petScalePercent = 100;
    private double _petAlphaPercent = 100;
    private bool _use3DArtwork = true;
    private string _appearanceNote = string.Empty;
    private ActionPreviewViewModel? _lastPreview;

    /// <summary>Creates the tab.</summary>
    /// <param name="owner">The panel view model that owns the settings and the pet.</param>
    public PetTabViewModel(MainViewModel owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));

        PreviewCells = BuildPreviewCells();

        SelectCharacterCommand = new RelayCommand(parameter =>
        {
            var character = parameter switch
            {
                PuppyCharacter value => value,
                string text => PuppyCharacterInfo.FromStored(text),
                _ => _owner.CurrentCharacter,
            };
            _owner.SelectCharacter(character);
        });

        // The run buttons stay enabled whatever the pet is doing. A button
        // that is greyed out because a flag drifted out of sync is a dead
        // end: the user clicks it, nothing happens, and the pet never comes
        // back. The commands report what the pet was really doing instead.
        StartCommand = new RelayCommand(_owner.StartPet);
        StopCommand = new RelayCommand(_owner.StopPet);
        ToggleRunCommand = new RelayCommand(() =>
        {
            if (_isRunning)
            {
                _owner.StopPet();
            }
            else
            {
                _owner.StartPet();
            }
        });
        SwitchCharacterCommand = new RelayCommand(_owner.SwitchCharacterNow);
        PreviewCommand = new RelayCommand(parameter =>
        {
            if (parameter is ActionPreviewViewModel cell)
            {
                Preview(cell.State);
            }
            else if (parameter is PuppyState state)
            {
                Preview(state);
            }
            else if (parameter is string text && Enum.TryParse<PuppyState>(text, ignoreCase: true, out var parsed))
            {
                Preview(parsed);
            }
        });
    }

    /// <summary>The controller of the overlay.</summary>
    public ObservableCollection<CharacterCardViewModel> CharacterCards { get; } =
        new ObservableCollection<CharacterCardViewModel>();

    /// <summary>The 13 preview cells, in <see cref="PuppyState"/> order.</summary>
    public IReadOnlyList<ActionPreviewViewModel> PreviewCells { get; }

    /// <summary>The gesture cheat sheet.</summary>
    public IReadOnlyList<GestureHint> GestureHints { get; } = new[]
    {
        new GestureHint("单击", "小狗卖个萌，随机说一句台词"),
        new GestureHint("双击", "打开聊天框，和它说话（两次点击间隔 0.6 秒内）"),
        new GestureHint("快速连点 5 下", "小狗会被晃晕，进入「晕乎乎」状态"),
        new GestureHint("长按", "呼出环形菜单：聊天 / 换伙伴 / 喂食 / 摸摸头 / 睡觉"),
        new GestureHint("拖拽", "换位置，松手后自动吸附到屏幕边缘"),
    };

    /// <summary>Picks a character by clicking its card.</summary>
    public RelayCommand SelectCharacterCommand { get; }

    /// <summary>Starts the overlay.</summary>
    public RelayCommand StartCommand { get; }

    /// <summary>Stops the overlay.</summary>
    public RelayCommand StopCommand { get; }

    /// <summary>Starts when the pet is stopped, stops it when it runs.</summary>
    public RelayCommand ToggleRunCommand { get; }

    /// <summary>Switches to the other character on the desktop.</summary>
    public RelayCommand SwitchCharacterCommand { get; }

    /// <summary>Plays one animation; the parameter is a cell, a state or its name.</summary>
    public RelayCommand PreviewCommand { get; }

    /// <summary>Whether the overlay is currently on the desktop.</summary>
    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            var changed = SetProperty(ref _isRunning, value);

            RaiseCanExecuteChanged();

            if (changed)
            {
                OnPropertiesChanged(
                    nameof(RunStateText),
                    nameof(RunStateBrushKey),
                    nameof(PrimaryActionText));
            }
        }
    }

    /// <summary>
    /// Tells the bound buttons to ask their commands again whether they may
    /// run.
    /// </summary>
    public void RaiseCanExecuteChanged()
    {
        StartCommand.RaiseCanExecuteChanged();
        StopCommand.RaiseCanExecuteChanged();
        ToggleRunCommand.RaiseCanExecuteChanged();
        SwitchCharacterCommand.RaiseCanExecuteChanged();
    }

    /// <summary>"桌宠正在陪伴你" / "桌宠已收起".</summary>
    public string RunStateText => _isRunning ? "桌宠正在陪伴你" : "桌宠已收起";

    /// <summary>Resource key of the status dot colour.</summary>
    public string RunStateBrushKey => _isRunning ? "PuppyStatusOnBrush" : "PuppyStatusOffBrush";

    /// <summary>The label of the big primary button.</summary>
    public string PrimaryActionText =>
        _isRunning ? "停止桌宠" : $"启动桌宠 · {PuppyCharacterInfo.Label(_selectedCharacter)}";

    /// <summary>The character the user picked.</summary>
    public PuppyCharacter SelectedCharacter
    {
        get => _selectedCharacter;
        set
        {
            if (!SetProperty(ref _selectedCharacter, value))
            {
                return;
            }

            foreach (var card in CharacterCards)
            {
                card.IsSelected = card.Character == value;
            }

            OnPropertyChanged(nameof(PrimaryActionText));
        }
    }

    /// <summary>
    /// Whether the pet is drawn with the 3D sprite sheets.
    /// </summary>
    /// <remarks>
    /// The 3D puppy is rendered in Unreal and carries the 13 state
    /// animations; the flat artwork fakes them with transforms and
    /// particles.
    /// </remarks>
    public bool Use3DArtwork
    {
        get => _use3DArtwork;
        set
        {
            if (!SetProperty(ref _use3DArtwork, value))
            {
                return;
            }

            if (!_owner.IsApplyingSettings)
            {
                _owner.Change3DArtwork(value);
            }
        }
    }

    /// <summary>Current animation of the pet, as a Chinese label.</summary>
    public string CurrentAction
    {
        get => _currentAction;
        private set => SetProperty(ref _currentAction, value);
    }

    /// <summary>Pet size in percent (50 - 150).</summary>
    public double PetScalePercent
    {
        get => _petScalePercent;
        set
        {
            // Rounded away from zero: the banker's rounding of Math.Round maps
            // 50.5 to 50 and 51.5 to 52, so two neighbouring positions of the
            // slider could produce the same value - and the slider then looked
            // like it was stuck.
            var clamped = Math.Clamp(
                Math.Round(value, MidpointRounding.AwayFromZero),
                AppSettings.MinScale * 100,
                AppSettings.MaxScale * 100);
            if (!SetProperty(ref _petScalePercent, clamped))
            {
                return;
            }

            if (!_owner.IsApplyingSettings)
            {
                _owner.ChangePetScale((float)(clamped / 100.0));
            }

            OnPropertyChanged(nameof(ScaleLabel));
        }
    }

    /// <summary>Pet opacity in percent (30 - 100).</summary>
    public double PetAlphaPercent
    {
        get => _petAlphaPercent;
        set
        {
            var clamped = Math.Clamp(
                Math.Round(value, MidpointRounding.AwayFromZero),
                AppSettings.MinAlpha * 100,
                AppSettings.MaxAlpha * 100);
            if (!SetProperty(ref _petAlphaPercent, clamped))
            {
                return;
            }

            if (!_owner.IsApplyingSettings)
            {
                _owner.ChangePetAlpha((float)(clamped / 100.0));
            }

            OnPropertyChanged(nameof(AlphaLabel));
        }
    }

    /// <summary>"120%" - what the size slider shows while dragging.</summary>
    public string ScaleLabel => $"{_petScalePercent:0}%";

    /// <summary>"80%" - what the opacity slider shows while dragging.</summary>
    public string AlphaLabel => $"{_petAlphaPercent:0}%";

    /// <summary>
    /// Explains whether the last size/opacity change reached the running pet.
    /// </summary>
    public string AppearanceNote
    {
        get => _appearanceNote;
        set => SetProperty(ref _appearanceNote, value);
    }

    /// <summary>Applies a settings snapshot to the tab.</summary>
    /// <param name="settings">The newest snapshot.</param>
    public void ApplySettings(AppSettings settings)
    {
        SelectedCharacter = settings.SelectedCharacter;
        PetScalePercent = Math.Round(settings.PetScale * 100);
        PetAlphaPercent = Math.Round(settings.PetAlpha * 100);
        Use3DArtwork = settings.Use3DArtwork;
    }

    /// <summary>Reflects the current action of the pet on the preview grid.</summary>
    /// <param name="state">The animation the pet is playing.</param>
    public void HighlightAction(PuppyState state)
    {
        foreach (var cell in PreviewCells)
        {
            cell.IsCurrent = cell.State == state;
        }

        CurrentAction = LabelOf(state);
    }

    /// <summary>Chinese label of a state.</summary>
    /// <param name="state">The state.</param>
    public static string LabelOf(PuppyState state) =>
        PreviewCells13.FirstOrDefault(cell => cell.State == state).Label ?? state.ToString();

    /// <summary>The labels of the 13 states, indexed by enum value.</summary>
    private static readonly (PuppyState State, string Label, string Emoji, string Shortcut)[] PreviewCells13 =
    {
        (PuppyState.Idle, "待机", "🐾", "1"),
        (PuppyState.Walk, "漫步", "👣", "2"),
        (PuppyState.Happy, "开心", "😊", "3"),
        (PuppyState.Eat, "进食", "🍚", "4"),
        (PuppyState.Sleep, "睡觉", "💤", "5"),
        (PuppyState.Dragged, "被拎起", "🪝", "6"),
        (PuppyState.Talking, "说话", "💬", "7"),
        (PuppyState.Dizzy, "晕乎乎", "💫", "8"),
        (PuppyState.Signature, "招牌动作", "💗", "9"),
        (PuppyState.Jump, "蹦跳", "⤴", "0"),
        (PuppyState.Spin, "转身", "🔄", "-"),
        (PuppyState.Wave, "打招呼", "👋", "="),
        (PuppyState.Laugh, "大笑", "😄", "`"),
    };

    private static List<ActionPreviewViewModel> BuildPreviewCells() =>
        PreviewCells13
            .Select(cell => new ActionPreviewViewModel(cell.State, cell.Label, cell.Emoji, cell.Shortcut))
            .ToList();

    private void Preview(PuppyState state)
    {
        _lastPreview = PreviewCells.FirstOrDefault(cell => cell.State == state);
        if (!_owner.PreviewState(state))
        {
            _owner.Report(
                NoticeKind.Warning,
                "桌宠还没启动——先点「启动桌宠」，动作预览才能落到桌面上。");
            return;
        }

        HighlightAction(state);
    }
}
