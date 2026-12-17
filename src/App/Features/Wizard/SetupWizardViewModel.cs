using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Koy.Core.Diagnostics;
using Koy.Core.Settings;
using Koy.Platform.Shell;

namespace Koy.App.Features.Wizard;

public sealed partial class SetupWizardViewModel : ObservableObject
{
    public const int LastStep = 3;

    private readonly SettingsStore _store;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStep1))]
    [NotifyPropertyChangedFor(nameof(IsStep2))]
    [NotifyPropertyChangedFor(nameof(IsStep3))]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    [NotifyPropertyChangedFor(nameof(NextButtonText))]
    private int _currentStep = 1;

    [ObservableProperty]
    private int _selectedLayoutIndex; // 0: Çentik ve dock, 1: Yalnız çentik, 2: Yalnız dock

    [ObservableProperty]
    private string _selectedLanguage = AppLanguage.SystemDefault;

    [ObservableProperty]
    private bool _runAtStartup = StartupService.IsInstalledBuild;

    public bool IsStep1 => CurrentStep == 1;
    public bool IsStep2 => CurrentStep == 2;
    public bool IsStep3 => CurrentStep == 3;
    public bool CanGoBack => CurrentStep > 1;
    public string NextButtonText => Koy.App.Resources.Strings.Get(CurrentStep == LastStep ? "WizStart" : "WizContinue");

    public event Action? Completed;

    public SetupWizardViewModel(SettingsStore? store = null)
    {
        _store = store ?? new SettingsStore(SettingsStore.DefaultPath);
    }

    [RelayCommand]
    private void Next()
    {
        if (CurrentStep < LastStep)
            CurrentStep++;
        else
            Complete();
    }

    [RelayCommand]
    private void Back()
    {
        if (CurrentStep > 1)
        {
            CurrentStep--;
        }
    }

    [RelayCommand]
    private void Complete()
    {
        _store.Save(SetupLayout.Apply(_store.Load(), SelectedLayoutIndex, SelectedLanguage, AppInfo.Version));

        // Geliştirme/taşınabilir çalıştırmada kullanıcı açıkça seçmediyse makinenin kurulu başlangıç kaydını ezme.
        if (RunAtStartup || StartupService.IsInstalledBuild || StartupService.IsEnabled)
            StartupService.SetEnabled(RunAtStartup);

        Completed?.Invoke();
    }
}
