using System.Reflection;

namespace LinePuppyDuo.App.ViewModels;

/// <summary>
/// The「关于」tab: version, both characters, what the pet can do, the privacy
/// note and the licence.
/// </summary>
/// <remarks>
/// The texts mirror the Android string resources
/// (<c>about_intro</c>, <c>about_ability_1..5</c>, <c>about_privacy</c>,
/// <c>about_credit</c>, <c>about_license</c>), with the two Android specific
/// sentences reworded for Windows (Keystore becomes DPAPI, "手机" becomes
/// "桌面").
/// </remarks>
public sealed class AboutTabViewModel
{
    /// <summary>The source repository of the Android original.</summary>
    public const string SourceUrl = "https://github.com/16364/line-puppy-duo";

    /// <summary>Creates the tab.</summary>
    /// <param name="owner">The panel view model that owns the character cards.</param>
    public AboutTabViewModel(MainViewModel owner)
    {
        CharacterCards = owner.CharacterCards;
    }

    /// <summary>
    /// The version string of the application assembly.
    /// </summary>
    /// <remarks>
    /// The csproj does not pin a version, so this falls back to 0.6.0 (the
    /// P6 milestone) when no informational version is present. It never throws:
    /// a missing assembly attribute must not break the about page.
    /// </remarks>
    public static string Version
    {
        get
        {
            try
            {
                var assembly = typeof(AboutTabViewModel).Assembly;
                var informational = assembly
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                    .InformationalVersion;
                if (!string.IsNullOrWhiteSpace(informational))
                {
                    // "1.2.3+abcdef" -> "1.2.3"
                    var plus = informational!.IndexOf('+');
                    return plus > 0 ? informational.Substring(0, plus) : informational;
                }

                return assembly.GetName().Version is { } version
                    ? $"{version.Major}.{version.Minor}.{version.Build}"
                    : "0.6.0";
            }
            catch
            {
                return "0.6.0";
            }
        }
    }

    /// <summary>The application title.</summary>
    public string Title => "线条小狗 · 双角色版";

    /// <summary>The subtitle with the port note.</summary>
    public string Subtitle => "Windows 移植版 · WPF + SkiaSharp";

    /// <summary>"版本 0.6.0（P6 控制面板）".</summary>
    public string VersionText => $"版本 {Version} · P6 控制面板";

    /// <summary>The one paragraph introduction.</summary>
    public string Intro =>
        "一只住在桌面上的线条小狗。两只小伙伴可以随时切换，拥有 13 种动画动作，" +
        "还能接入任意 OpenAI 兼容的大模型陪你聊天、撒娇、吐槽。";

    /// <summary>The two character profile cards.</summary>
    public IReadOnlyList<CharacterCardViewModel> CharacterCards { get; }

    /// <summary>The「它能做什么」list.</summary>
    public IReadOnlyList<FeatureItem> Abilities { get; } = new[]
    {
        new FeatureItem("桌面互动", "单击卖萌、双击聊天、快速连点 5 下把它晃晕"),
        new FeatureItem("随手挪位置", "拖到桌面任意角落，松手后自动吸附"),
        new FeatureItem("13 种动作", "待机、漫步、开心、进食、睡觉……全部可以在面板里预览"),
        new FeatureItem("会聊天", "接入 OpenAI / DeepSeek / Moonshot / 通义 / Ollama 后就能对话"),
        new FeatureItem("双角色人设", "马尔济斯和小金毛各有独立的 System Prompt，可自由改写"),
    };

    /// <summary>The privacy note.</summary>
    public string Privacy =>
        "API Key 用 Windows DPAPI 加密后保存在本机（%APPDATA%\\LinePuppyDuo\\secret.json），" +
        "只有当前 Windows 账户能解密，不会明文落盘，也不会随备份迁移。" +
        "聊天记录同样只留在本机；只有你配置的大模型接口才会收到对话内容。";

    /// <summary>The character credit.</summary>
    public string Credit =>
        "角色原型来自韩国插画师 moonlab_studio 的「线条小狗」。本项目为个人学习 / 同人作品，" +
        "商标与角色版权归原作者所有。";

    /// <summary>The licence line.</summary>
    public string License => "MIT License，源码公开于 GitHub：16364/line-puppy-duo";

    /// <summary>The port note about the Kotlin original.</summary>
    public string PortNote =>
        "Android 原版与 Windows 移植共用同一批单元测试契约；面板文案、模型预设与双角色人设都直接取自 Core 层的纯逻辑实现。";
}
