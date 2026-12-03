using System.ComponentModel;
using System.Globalization;
using System.Windows.Threading;
using Koy.App.Features.Notch;
using Koy.App.Features.Notch.OSD;
using Koy.App.Resources;
using Koy.Core.Notch;
using Koy.Core.Notifications;
using Koy.Core.Tasks;
using Microsoft.Win32;

namespace Koy.App.Features.Focus;

/// <summary>
/// Saatli görevin vakti gelince çentikte "Tamamla" düğmeli kart gösterir. NotchFeature kurar, görev sayfasından
/// bağımsız yaşar (hatırlatmanın anlamı sayfa kapalıyken de çalışmasıdır). Yoklama yok (AGENTS #5): tek
/// <see cref="DispatcherTimer"/> sıradaki vakte kurulur; görev eklenince/düzenlenince/tamamlanınca/silinince,
/// uykudan dönünce ve sistem saati değişince yeniden kurulur. Saatli açık görev yoksa zamanlayıcı hiç kurulmaz.
/// Kararlar Core'da (<see cref="TaskReminders"/>, <see cref="TaskReminderTracker"/>).
/// <para>
/// Kararlar: (1) Açılışta vakti çoktan geçmiş görevler hatırlatılmaz (listede zaten "şimdi" görünür); açıkken vakti
/// gelen (uykuda gelenler dahil, en çok 1 saat eskimiş) bir kez hatırlatılır. (2) Rahatsız Etme açıkken vakti gelen
/// görev, bildirim kartlarındaki gibi atlanır (sonradan gösterilmez). (3) Kart, başka gösterge sürerken ya da çentik
/// açıkken sırada bekler, kapanınca gelir.
/// </para>
/// </summary>
internal sealed class TaskReminderService : IDisposable
{
    // Kayıt süreç ömrü boyunca tutulur: ayar değişince NotchFeature yeniden kurulsa da aynı görev ikinci kez çıkmaz.
    private static readonly TaskReminderTracker s_tracker = new();
    private static bool s_baselined;

    /// <summary>Kartın ekranda kalma süresi (bildirimden uzun: hatırlatma kaçırılmasın).</summary>
    public static readonly TimeSpan CardDuration = TimeSpan.FromSeconds(12);

    // DispatcherTimer aralığı int milisaniyeyle sınırlı (~24 gün); daha uzak vakitte tik gelince yeniden kurulur.
    private static readonly TimeSpan MaxDelay = TimeSpan.FromDays(20);

    // Görev eklenirken yazılan geçmiş saat ("dün 10:00" gibi kayıt) anında kart çıkarmasın; bu kadar eski olan sessizleşir.
    private static readonly TimeSpan EditGrace = TimeSpan.FromMinutes(1);

    private readonly ITaskService _tasks;
    private readonly Func<NotchViewModel?> _target;
    private readonly Func<bool> _isDoNotDisturb;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _timer;
    private readonly Queue<TaskItem> _pending = new();

    private OsdIndicatorViewModel? _osd;
    private NotchViewModel? _waitViewModel;
    private NotchCard? _shownCard;
    private Guid _shownTaskId;
    private bool _showing;
    private bool _started;
    private bool _disposed;

    public TaskReminderService(ITaskService tasks, Func<NotchViewModel?> target, Func<bool> isDoNotDisturb, Dispatcher dispatcher)
    {
        _tasks = tasks;
        _target = target;
        _isDoNotDisturb = isDoNotDisturb;
        _dispatcher = dispatcher;
        _timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher);
        _timer.Tick += OnTimerTick;
    }

    public void Start()
    {
        if (_started || _disposed)
            return;

        _started = true;
        _tasks.Changed += OnTasksChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.TimeChanged += OnTimeChanged;

        if (!s_baselined)
        {
            s_baselined = true;
            s_tracker.Baseline(AllTasks(), DateTime.Now);
        }

        Rearm(quietBefore: null);
    }

    private IReadOnlyList<TaskItem> AllTasks() => _tasks.GetRange(DateOnly.MinValue, DateOnly.MaxValue);

    // Servis olayı değişikliği yapan iş parçacığından gelir; zamanlayıcıya yalnız UI iş parçacığından dokunulur.
    private void OnTasksChanged(object? sender, EventArgs e) => Post(() => Rearm(quietBefore: DateTime.Now - EditGrace));

    // SystemEvents kendi iş parçacığından bildirir. Uykuda gelen vakitler dönüşte hatırlatılır (eskimemişse).
    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
            Post(() => Rearm(quietBefore: null));
    }

    // Saat elle ileri/geri alındı: eski vakit hesabı geçersiz. Geri alınan saatte vakit yeniden "gelecek" olur.
    private void OnTimeChanged(object? sender, EventArgs e) => Post(() => Rearm(quietBefore: DateTime.Now - EditGrace));

    private void Post(Action action)
    {
        if (_dispatcher.CheckAccess())
        {
            if (!_disposed)
                action();
            return;
        }

        _dispatcher.InvokeAsync(() =>
        {
            if (!_disposed)
                action();
        });
    }

    private void OnTimerTick(object? sender, EventArgs e) => Rearm(quietBefore: null);

    /// <summary>
    /// Vakti gelenleri sıraya alır, zamanlayıcıyı sıradaki vakte kurar (yoksa durdurur).
    /// <paramref name="quietBefore"/>: bundan önce vakti geçmişler hatırlatılmadan "hatırlatıldı" sayılır.
    /// </summary>
    private void Rearm(DateTime? quietBefore)
    {
        _timer.Stop();
        var tasks = AllTasks();
        var now = DateTime.Now;

        if (quietBefore is { } cutoff)
            s_tracker.Baseline(tasks, cutoff);

        var due = s_tracker.TakeDue(tasks, now);
        if (due.Count > 0 && !_isDoNotDisturb())
        {
            foreach (var task in due)
                _pending.Enqueue(task);
            Pump();
        }

        if (s_tracker.NextDue(tasks, now) is { } next)
        {
            var delay = next - now;
            _timer.Interval = delay > MaxDelay ? MaxDelay : delay;
            _timer.Start();
        }
    }

    /// <summary>Kaldırılan monitörün görünüm modeli bu servise bağlıysa kancaları ve kilitli gösterim durumunu temizler.</summary>
    public bool DetachFrom(NotchViewModel viewModel)
    {
        var affected = false;
        if (ReferenceEquals(_waitViewModel, viewModel))
        {
            StopWaiting();
            affected = true;
        }

        if (ReferenceEquals(_osd, viewModel.Osd))
        {
            UnhookOsd();
            affected = true;
        }

        return affected;
    }

    /// <summary>Monitör eklendiğinde veya değiştiğinde bekleyen hatırlatmayı yeni hedefe dener.</summary>
    public void RetryPending() => Pump();

    /// <summary>Sıradaki hatırlatmayı gösterir; başka gösterge sürüyorsa ya da çentik açıksa bekler.</summary>
    private void Pump()
    {
        if (_disposed || _showing || _pending.Count == 0)
            return;

        var viewModel = _target();
        if (viewModel is null)
            return;

        HookOsd(viewModel.Osd);
        if (viewModel.Osd.IsActive)
            return; // Dismissed olayı yeniden dener.

        if (viewModel.State == NotchState.Expanded)
        {
            if (!ReferenceEquals(_waitViewModel, viewModel))
            {
                StopWaiting();
                _waitViewModel = viewModel;
                viewModel.PropertyChanged += OnWaitViewModelChanged;
            }

            return;
        }

        StopWaiting();
        while (_pending.Count > 0)
        {
            var task = _pending.Dequeue();
            // Beklerken tamamlanmış ya da silinmiş olabilir.
            if (!IsStillOpen(task.Id))
                continue;

            var header = string.Format(CultureInfo.CurrentCulture, Strings.Get("TaskReminderHeader"),
                task.Time is { } time ? TaskViews.FormatTime(time) : "");
            var card = new NotchCard(
                NotchCardKind.TaskReminder,
                NotificationPresentation.Truncate(task.Title, NotificationPresentation.MaxTitleLength),
                "",
                Strings.Get("TaskReminderComplete"),
                Header: header);

            _shownCard = card;
            _shownTaskId = task.Id;
            _showing = true;
            if (!viewModel.Osd.ShowCard(card, CardDuration))
            {
                _showing = false;
                _shownCard = null;
                _pending.Enqueue(task); // Çentik o arada açıldı: kapanınca yeniden denenir.
            }

            return;
        }
    }

    private bool IsStillOpen(Guid id) => AllTasks().Any(t => t.Id == id && !t.Done);

    private void HookOsd(OsdIndicatorViewModel osd)
    {
        if (ReferenceEquals(_osd, osd))
            return;

        UnhookOsd();
        _osd = osd;
        osd.PrimaryActionRequested += OnPrimaryAction;
        osd.Dismissed += OnOsdDismissed;
    }

    private void UnhookOsd()
    {
        if (_osd is null)
            return;

        _osd.PrimaryActionRequested -= OnPrimaryAction;
        _osd.Dismissed -= OnOsdDismissed;
        _osd = null;
        _showing = false;
    }

    // "Tamamla": Dismiss() bu olaydan önce çalışır, bu yüzden kartı ve görevi ayrı alanlarda tutarız.
    private void OnPrimaryAction(NotchCard card)
    {
        if (card.Kind == NotchCardKind.TaskReminder && ReferenceEquals(card, _shownCard))
            _tasks.SetDone(_shownTaskId, true);
    }

    // Süre doldu, × ile ya da Tamamla ile kapandı (ya da başka gösterge kartın yerini aldı): sıradaki bir sonraki turda gelir.
    private void OnOsdDismissed(object? sender, EventArgs e)
    {
        _showing = false;
        _dispatcher.InvokeAsync(Pump, DispatcherPriority.Background);
    }

    private void OnWaitViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NotchViewModel.State) && sender is NotchViewModel { State: not NotchState.Expanded })
        {
            StopWaiting();
            Pump();
        }
    }

    private void StopWaiting()
    {
        if (_waitViewModel is null)
            return;

        _waitViewModel.PropertyChanged -= OnWaitViewModelChanged;
        _waitViewModel = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        if (_started)
        {
            _tasks.Changed -= OnTasksChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.TimeChanged -= OnTimeChanged;
        }

        StopWaiting();
        UnhookOsd();
        _pending.Clear();
    }
}
