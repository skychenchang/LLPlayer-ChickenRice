using System.IO;
using FlyleafLib;
using FlyleafLib.ChickenRice;
using LLPlayer.Extensions;
using LLPlayer.Services;
using Prism.Dialogs;

namespace LLPlayer.ViewModels;

/// <summary>Detects the hardware, recommends the matching "translate" package and installs it.</summary>
public class ChickenRiceEngineDialogVM : Bindable, IDialogAware
{
    public FlyleafManager FL { get; }

    private readonly ChickenRiceInstaller _installer = new();
    private CancellationTokenSource? _cts;
    private ChickenRiceHardware _hardware = new(false, 0, 0, []);
    private ChickenRiceRecommendation _recommendation = new(ChickenRiceRecommendationStatus.DetectionFailed, "", "int8", false, "");
    private bool _canCancel;
    private bool _detecting;

    public ChickenRiceEngineDialogVM(FlyleafManager fl)
    {
        FL = fl;
        StartDetection();
    }

    public string Title { get; set => Set(ref field, value); } = $"ChickenRice Engine - {App.Name}";
    public DialogCloseListener RequestClose { get; }

    public string HardwareSummary { get; private set => Set(ref field, value); } = "";
    public string GpuSummary { get; private set => Set(ref field, value); } = "";
    public string RecommendationTitle { get; private set => Set(ref field, value); } = "";
    public string ReasonText { get; private set => Set(ref field, value); } = "";
    public string StatusText { get; private set => Set(ref field, value); } = "";
    public string StageText { get; private set => Set(ref field, value); } = "";
    public string ErrorText { get; private set => Set(ref field, value); } = "";
    public bool HasError { get; private set => Set(ref field, value); }
    public bool IsBusy { get; private set => Set(ref field, value); }
    public double Progress { get; private set => Set(ref field, value); }

    public IReadOnlyList<string> Packages => ChickenRiceCatalog.AllPackages;

    private string _selectedPackage = "";
    public string SelectedPackage
    {
        get => _selectedPackage;
        set
        {
            if (Set(ref _selectedPackage, value))
                OnPropertyChanged(nameof(CanInstall));
        }
    }

    public bool Installed => File.Exists(ChickenRiceConfig.DefaultEnginePath);
    public bool CanInstall => !IsBusy && !string.IsNullOrWhiteSpace(SelectedPackage);

    /// <summary>Cancelling is only meaningful before the package is verified and extracted.</summary>
    public bool CanCancel => IsBusy && _canCancel;

    public DelegateCommand CmdDetect => field ??= new(() =>
    {
        StartDetection();
    });

    public AsyncDelegateCommand CmdInstall => field ??= new(async () =>
    {
        if (IsBusy || string.IsNullOrWhiteSpace(SelectedPackage))
            return;

        string packageId = SelectedPackage;

        IsBusy = true;
        HasError = false;
        ErrorText = "";
        Progress = 0;
        StageText = "";
        StatusText = "";
        _canCancel = true;
        _cts = new CancellationTokenSource();

        try
        {
            await _installer.InstallAsync(
                packageId,
                new Progress<ChickenRiceInstallProgress>(p =>
                {
                    _canCancel = p.Stage is "resolving" or "downloading";
                    Progress = Math.Clamp(p.Fraction, 0, 1) * 100;

                    StageText = p.Stage switch
                    {
                        "resolving" => MenuStrings.Translate("Fetching package manifest..."),
                        "downloading" => MenuStrings.Format("Downloading... {0} (resumable)", p.Detail),
                        "verifying" => MenuStrings.Translate("Verifying SHA-256 checksum..."),
                        // SevenZipSharp.Lite exposes no cancel hook: say so instead of
                        // leaving the user wondering why cancel is greyed out.
                        "extracting" => MenuStrings.Format("Extracting... {0}% (this step cannot be cancelled)", (int)(p.Fraction * 100)),
                        "installing" => MenuStrings.Translate("Installing engine..."),
                        "done" => MenuStrings.Translate("Engine installed successfully"),
                        _ => p.Stage
                    };

                    OnPropertyChanged(nameof(CanCancel));
                }),
                _cts.Token);

            ApplyConfiguration(packageId);

            // Persist immediately: without this the installed engine's settings are
            // lost when the settings dialog is closed with Cancel instead of OK.
            FL.Action.SaveAllConfig();

            StatusText = MenuStrings.Translate("Engine installed successfully");
            StageText = "";
            Progress = 100;
        }
        catch (OperationCanceledException)
        {
            StatusText = MenuStrings.Translate("Download cancelled");
            StageText = "";
            Progress = 0;
        }
        catch (ChickenRiceInstallException ex)
        {
            HasError = true;
            ErrorText = Describe(ex);
            StatusText = MenuStrings.Translate("Installation failed");
            StageText = "";
        }
        catch (Exception ex)
        {
            HasError = true;
            ErrorText = ex.Message;
            StatusText = MenuStrings.Translate("Installation failed");
            StageText = "";
        }
        finally
        {
            IsBusy = false;
            _canCancel = false;
            _cts?.Dispose();
            _cts = null;
            OnPropertyChanged(nameof(CanCancel));
            OnPropertyChanged(nameof(CanInstall));
            OnPropertyChanged(nameof(Installed));
        }
    });

    public DelegateCommand CmdCancel => field ??= new(() =>
    {
        if (CanCancel)
            _cts?.Cancel();
    });

    public DelegateCommand CmdOpenBrowser => field ??= new(() =>
    {
        HyperlinkHelper.OpenUrlInBrowser(
            $"https://github.com/{ChickenRiceCatalog.Repo}/releases/tag/{ChickenRiceCatalog.DefaultTag}");
    });

    public DelegateCommand CmdClose => field ??= new(() =>
    {
        if (CanCloseDialog())
            RequestClose.Invoke(new DialogResult(ButtonResult.Cancel));
    });

    private static string Describe(ChickenRiceInstallException ex)
    {
        string text = ex.Code switch
        {
            ChickenRiceInstallError.Network => MenuStrings.Format(
                "Cannot reach GitHub (network or proxy). Technical detail: {0}", ex.Args.ElementAtOrDefault(1)),
            ChickenRiceInstallError.DiskSpace => MenuStrings.Format(
                "Not enough disk space: about {0} GB is needed (download + extraction), {1} GB free.",
                ex.Args.ElementAtOrDefault(0), ex.Args.ElementAtOrDefault(1)),
            ChickenRiceInstallError.NoPackage => MenuStrings.Format(
                "No translate package found for {0}.", ex.Args.ElementAtOrDefault(0)),
            ChickenRiceInstallError.Incomplete => MenuStrings.Format(
                "Part {0} is incomplete ({1} of {2} bytes). Retry to resume.",
                ex.Args.ElementAtOrDefault(0), ex.Args.ElementAtOrDefault(1), ex.Args.ElementAtOrDefault(2)),
            ChickenRiceInstallError.Checksum => MenuStrings.Format(
                "Checksum mismatch for {0}: the parts were damaged and removed. Download again.",
                ex.Args.ElementAtOrDefault(0)),
            ChickenRiceInstallError.CorruptPackage => MenuStrings.Format(
                "The package {0} is invalid (infer.exe is missing).", ex.Args.ElementAtOrDefault(0)),
            ChickenRiceInstallError.TargetLocked => MenuStrings.Format(
                "The engine folder is in use. Stop speech recognition and retry. ({0})",
                ex.Args.ElementAtOrDefault(0)),
            _ => ex.Message
        };

        if (ex.Code == ChickenRiceInstallError.Incomplete)
            text += " " + MenuStrings.Translate("Partial downloads were kept; retry resumes.");

        return text;
    }

    /// <summary>
    /// Runs the hardware probes (nvidia-smi can take seconds) off the UI thread
    /// and renders the result when it returns.
    /// </summary>
    private void StartDetection()
    {
        if (_detecting)
            return;

        _detecting = true;
        HasError = false;
        ErrorText = "";
        StageText = MenuStrings.Translate("Detecting hardware...");

        System.Threading.Tasks.Task.Run(() =>
        {
            ChickenRiceHardware hardware;
            ChickenRiceRecommendation recommendation;
            try
            {
                hardware = ChickenRiceHardwareDetector.Detect();
                recommendation = ChickenRiceCatalog.Recommend(hardware);
            }
            catch (Exception ex)
            {
                hardware = new(false, 0, 0, []);
                recommendation = new(ChickenRiceRecommendationStatus.DetectionFailed, "", "int8", false, ex.Message);
            }

            void Apply()
            {
                _hardware = hardware;
                _recommendation = recommendation;
                _detecting = false;
                StageText = "";
                RenderDetection();
            }

            // Console hosts (dialogprobe) have no Application instance.
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is not null)
                dispatcher.BeginInvoke(Apply);
            else
                Apply();
        });
    }

    private void RenderDetection()
    {
        HardwareSummary = MenuStrings.Format(
            "System: Windows x64 {0}, RAM {1} GB, free disk {2} GB",
            MenuStrings.Translate(_hardware.IsWindows64 ? "supported" : "not supported"),
            _hardware.RamBytes / 1024 / 1024 / 1024,
            _hardware.DiskFreeBytes / 1024 / 1024 / 1024);

        ChickenRiceGpu? gpu = _hardware.Gpus
            .OrderByDescending(g => g.VramBytes)
            .FirstOrDefault();

        GpuSummary = gpu is null
            ? MenuStrings.Translate("GPU: not detected")
            : MenuStrings.Format("GPU: {0} | VRAM {1} GB | driver {2} | CUDA {3}",
                gpu.Name, gpu.VramGb.ToString("0.#"), gpu.DriverVersion, gpu.CudaVersion);

        if (!string.IsNullOrWhiteSpace(_recommendation.PackageId))
            SelectedPackage = _recommendation.PackageId;

        RenderRecommendation();
    }

    private void RenderRecommendation()
    {
        string[] d = _recommendation.Detail.Split('|');
        string name = d.Length > 0 ? d[0] : "-";
        string driver = d.Length > 1 ? d[1] : "-";
        string cuda = d.Length > 2 ? d[2] : "-";
        string vram = d.Length > 3 ? d[3] : "-";

        switch (_recommendation.Status)
        {
            case ChickenRiceRecommendationStatus.Ok:
                RecommendationTitle = MenuStrings.Format(
                    "Recommended: {0}-translate ({1} GB download)",
                    _recommendation.PackageId, PackageGb(_recommendation.PackageId));
                ReasonText = MenuStrings.Format(
                    "Detected {0} (VRAM {1}, driver {2}, CUDA {3}); selected runtime {4}; compute type {5}.",
                    name, vram, driver, cuda, _recommendation.PackageId, _recommendation.ComputeType);
                break;

            case ChickenRiceRecommendationStatus.CpuOnly:
                RecommendationTitle = MenuStrings.Translate("No compatible GPU: CPU mode (cu118 package)");
                ReasonText = MenuStrings.Translate(
                    "CPU mode is slower but works without a supported GPU. Compute type: int8.");
                break;

            case ChickenRiceRecommendationStatus.DriverTooOld:
                RecommendationTitle = MenuStrings.Translate("Driver too old: update the NVIDIA driver first");
                ReasonText = MenuStrings.Format(
                    "GPU {0} (driver {1}, CUDA {2}) needs a newer driver for the matching CUDA runtime. RTX 50 requires driver >= 570 and CUDA 12.8.",
                    name, driver, cuda);
                break;

            case ChickenRiceRecommendationStatus.UnsupportedGpu:
                RecommendationTitle = MenuStrings.Translate("This GPU is not supported (gfx115x): use CPU mode");
                ReasonText = MenuStrings.Translate(
                    "The integrated GPU architecture has no ROCm package. Choose CPU mode or open the releases page.");
                break;

            case ChickenRiceRecommendationStatus.UnsupportedPlatform:
                RecommendationTitle = MenuStrings.Translate("Unsupported platform: Windows x64 only");
                ReasonText = MenuStrings.Translate("ChickenRice packages are built for Windows x64.");
                break;

            default:
                RecommendationTitle = MenuStrings.Translate("Hardware detection failed");
                ReasonText = MenuStrings.Translate(
                    "Detection failed. Choose a package manually or open the releases page.");
                break;
        }
    }

    private void ApplyConfiguration(string packageId)
    {
        ChickenRiceConfig config = FL.PlayerConfig.Subtitles.ChickenRiceConfig;

        if (config.UseManualEngine && !string.IsNullOrWhiteSpace(config.ManualEnginePath))
        {
            // Never override an explicit user path.
            return;
        }

        bool useGpu = _recommendation.UseGpu && packageId == _recommendation.PackageId;

        config.Device = useGpu ? "cuda" : "cpu";
        config.ComputeType = _recommendation.ComputeType;
        config.ModelDirectory = "models";
        config.Task = "translate";
        config.InstalledPackageId = packageId;
    }

    private static string PackageGb(string packageId)
        => ChickenRiceCatalog.PackageBytes.TryGetValue(packageId, out long bytes)
            ? (bytes / 1024.0 / 1024 / 1024).ToString("0.0")
            : "?";

    public bool CanCloseDialog() => !IsBusy;
    public void OnDialogClosed()
    {
        // A download that is still running must not outlive the dialog.
        if (IsBusy)
            _cts?.Cancel();
    }

    public void OnDialogOpened(IDialogParameters parameters)
    {
        StartDetection();
    }
}
