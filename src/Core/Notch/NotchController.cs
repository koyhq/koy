namespace Koy.Core.Notch;

/// <summary>
/// Notch durumunu, panellerini ve zamanlayıcılarını yöneten saf iş mantığı denetleyicisi.
/// </summary>
public sealed class NotchController : IDisposable
{
    private readonly TimeProvider _timeProvider;
    private readonly List<NotchPanel> _enabledPanels = [NotchPanel.Home];
    private ITimer? _autoPeekTimer;
    private ITimer? _mouseLeaveTimer;
    private bool _disposed;

    public event EventHandler<NotchState>? StateChanged;
    public event EventHandler<NotchPanel>? PanelChanged;
    public event Action<int>? PanelTransitionTriggered;

    /// <summary>Açık paneller listesi (kümesi ya da sırası) değişti; sekme çubuğu yeniden kurulmalı.</summary>
    public event EventHandler? EnabledPanelsChanged;

    public NotchState State { get; private set; } = NotchState.Collapsed;
    public NotchPanel CurrentPanel { get; private set; } = NotchPanel.Home;
    public bool IsMouseOver { get; private set; }
    public IReadOnlyList<NotchPanel> EnabledPanels => _enabledPanels;

    /// <summary>
    /// Açılma davranışı: true ise fare üzerine gelince çentik doğrudan açılır; false ise önce küçük bir ipucu
    /// (Peek) görünür, tıklayınca açılır (ayar: 0 = üzerine gelince, 1 = tıklayınca).
    /// </summary>
    public bool OpenOnHover { get; set; }

    /// <summary>Üzerine gelince açılmadan önce bekleme (ms, 0–2000; issue #78). Beklerken çentik ipucu (Peek) gösterir.</summary>
    public int OpenDelayMs
    {
        get => _openDelayMs;
        set => _openDelayMs = NotchOpenPolicy.ClampDelay(value);
    }

    /// <summary>İmleç çıkınca kapanmadan önce bekleme (ms, 0–2000). Varsayılan bugünkü 400 ms.</summary>
    public int CloseDelayMs
    {
        get => _closeDelayMs;
        set => _closeDelayMs = NotchOpenPolicy.ClampDelay(value);
    }

    private int _openDelayMs;
    private int _closeDelayMs = NotchOpenPolicy.DefaultCloseDelayMs;
    private ITimer? _hoverOpenTimer;
    private bool _hoverOpenSuppressed;
    private bool _suppressedUntilMouseLeave;

    /// <summary>Üzerine gelince açılmanın (Expanded veya Peek) şu an bastırılıp bastırılmadığını gösterir.</summary>
    public bool IsHoverOpenSuppressed => _hoverOpenSuppressed || _suppressedUntilMouseLeave;

    /// <summary>
    /// OSD/kart görünürken fareyle üzerine gelerek çentiğin açılmasını (Expanded ve Peek) bastırır.
    /// İmleç çentik üzerindeyken bastırma kalkarsa, imleç çıkana (<see cref="OnMouseLeave"/>) kadar bastırma sürer.
    /// </summary>
    public void SetHoverOpenSuppressed(bool suppressed)
    {
        if (_hoverOpenSuppressed == suppressed)
            return;

        _hoverOpenSuppressed = suppressed;
        if (suppressed)
        {
            _suppressedUntilMouseLeave = false;
            _hoverOpenTimer?.Dispose();
            _hoverOpenTimer = null;
        }
        else
        {
            _suppressedUntilMouseLeave = IsMouseOver;
        }
    }

    // Sekme sırası (kullanıcının sırası; boşsa varsayılan). Geçici eklenen panel (sürükle-bırakta Raf) bu sıraya göre yerleşir.
    private List<NotchPanel> _panelOrder = [.. NotchPanels.Order];

    /// <summary>Kullanıcının sekme sırasını kurar (<see cref="NotchPanels.NormalizeOrder"/>).</summary>
    public void SetPanelOrder(IEnumerable<string>? keys) => _panelOrder = NotchPanels.NormalizeOrder(keys);

    public NotchController(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public void SetEnabledPanels(IEnumerable<NotchPanel> panels)
    {
        _enabledPanels.Clear();
        _enabledPanels.AddRange(panels);
        if (_enabledPanels.Count == 0)
            _enabledPanels.Add(NotchPanel.Home);

        EnabledPanelsChanged?.Invoke(this, EventArgs.Empty);

        if (!_enabledPanels.Contains(CurrentPanel))
            SelectPanel(_enabledPanels[0]);
    }

    public void NextPanel()
    {
        if (_enabledPanels.Count <= 1)
            return;

        var currentIndex = _enabledPanels.IndexOf(CurrentPanel);
        var nextIndex = (currentIndex + 1) % _enabledPanels.Count;
        PanelTransitionTriggered?.Invoke(1);
        SelectPanel(_enabledPanels[nextIndex]);
    }

    public void PreviousPanel()
    {
        if (_enabledPanels.Count <= 1)
            return;

        var currentIndex = _enabledPanels.IndexOf(CurrentPanel);
        var prevIndex = (currentIndex - 1 + _enabledPanels.Count) % _enabledPanels.Count;
        PanelTransitionTriggered?.Invoke(-1);
        SelectPanel(_enabledPanels[prevIndex]);
    }

    /// <summary>
    /// Sekmeden doğrudan bir panele geçer; kayma yönü panellerin sırasına göre seçilir (sağdaki sekme sağdan gelir).
    /// </summary>
    public void GoToPanel(NotchPanel panel)
    {
        if (!_enabledPanels.Contains(panel) || CurrentPanel == panel)
            return;

        var direction = _enabledPanels.IndexOf(panel) > _enabledPanels.IndexOf(CurrentPanel) ? 1 : -1;
        PanelTransitionTriggered?.Invoke(direction);
        SelectPanel(panel);
    }

    public void SelectPanel(NotchPanel panel)
    {
        if (!_enabledPanels.Contains(panel) || CurrentPanel == panel)
            return;

        CurrentPanel = panel;
        PanelChanged?.Invoke(this, CurrentPanel);
    }

    /// <summary>
    /// Çentiği doğrudan Expanded durumuna geçirir ve isteğe bağlı olarak belirtilen paneli seçer.
    /// Sürükle-bırak veya doğrudan kullanıcı etkileşimi için kullanılır.
    /// </summary>
    public void Expand(NotchPanel? panel = null)
    {
        _autoPeekTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _mouseLeaveTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        SetState(NotchState.Expanded);
        if (panel.HasValue)
        {
            if (!_enabledPanels.Contains(panel.Value))
            {
                // Ayarlarda kapalı panel (ör. sürükle-bırakta Raf) geçici olarak listeye girer; sekme çubuğu da bilsin.
                _enabledPanels.Add(panel.Value);
                _enabledPanels.Sort((a, b) => _panelOrder.IndexOf(a).CompareTo(_panelOrder.IndexOf(b)));
                EnabledPanelsChanged?.Invoke(this, EventArgs.Empty);
            }
            SelectPanel(panel.Value);
        }
    }

    public void OnMouseEnter()
    {
        IsMouseOver = true;
        _mouseLeaveTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        if (IsHoverOpenSuppressed)
        {
            _hoverOpenTimer?.Dispose();
            _hoverOpenTimer = null;
            return;
        }

        if (OpenOnHover && State != NotchState.Expanded && OpenDelayMs == 0)
        {
            _autoPeekTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            SetState(NotchState.Expanded);
        }
        else if (State == NotchState.Collapsed)
        {
            SetState(NotchStateTransitions.Transition(State, NotchTrigger.MouseEnter));
        }

        // Gecikmeli açılma: imleç süre boyunca üstünde kalırsa açılır; çıkarsa zamanlayıcı bırakılır.
        if (OpenOnHover && State != NotchState.Expanded && OpenDelayMs > 0)
        {
            _hoverOpenTimer?.Dispose();
            _hoverOpenTimer = _timeProvider.CreateTimer(_ => OnHoverOpenTimeout(), null,
                TimeSpan.FromMilliseconds(OpenDelayMs), Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Gecikmeli açılmanın süresi doldu (zamanlayıcı ya da test çağırır).</summary>
    public void OnHoverOpenTimeout()
    {
        _hoverOpenTimer?.Dispose();
        _hoverOpenTimer = null;
        if (IsMouseOver && OpenOnHover && !IsHoverOpenSuppressed && State != NotchState.Expanded && !_disposed)
        {
            _autoPeekTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            SetState(NotchState.Expanded);
        }
    }

    public void OnMouseLeave()
    {
        IsMouseOver = false;
        _suppressedUntilMouseLeave = false;
        _hoverOpenTimer?.Dispose();
        _hoverOpenTimer = null;

        if (State == NotchState.Peek)
        {
            _autoPeekTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            SetState(NotchStateTransitions.Transition(State, NotchTrigger.MouseLeave));
        }
        else if (State == NotchState.Expanded && !IsPinned && !IsHeld)
        {
            StartMouseLeaveTimer();
        }
    }

    private void StartMouseLeaveTimer()
    {
        _mouseLeaveTimer?.Dispose();
        _mouseLeaveTimer = _timeProvider.CreateTimer(
            _ => OnMouseLeaveTimeout(),
            null,
            TimeSpan.FromMilliseconds(CloseDelayMs),
            Timeout.InfiniteTimeSpan);
    }

    // Geçici tutma: dosya seçici gibi çentiğin dışında açılan pencereler için. Kullanıcının iğnesinden (IsPinned)
    // ayrıdır: iğne simgesi yanmaz, kullanıcı seçimi bozulmaz. Sayaçlı: iç içe tutmalar birbirini açmaz.
    private int _holds;

    /// <summary>Bir pencere (ör. dosya seçici) açık olduğu için çentik kapanmaz: fare ayrılsa da, çentiğe tıklansa da.</summary>
    public bool IsHeld => _holds > 0;

    /// <summary>Tutmayı başlatır; her çağrı bir <see cref="ReleaseHold"/> ile eşlenmelidir.</summary>
    public void HoldOpen()
    {
        _mouseLeaveTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _holds++;
    }

    /// <summary>Tutmayı bırakır. Sonuncusu bırakılınca fare dışarıdaysa her zamanki gecikmeyle kapanma başlar.</summary>
    public void ReleaseHold()
    {
        if (_holds == 0)
            return;

        if (--_holds == 0 && State == NotchState.Expanded && !IsMouseOver && !IsPinned)
            StartMouseLeaveTimer();
    }

    /// <summary>"Çentiği açık tut": açıkken fare çıkınca kapanmaz. Çentik kapanınca (tıklamayla) kendiliğinden kalkar.</summary>
    public bool IsPinned { get; private set; }

    public event EventHandler? PinnedChanged;

    public void TogglePinned() => SetPinned(!IsPinned);

    public void SetPinned(bool pinned)
    {
        // Yalnız açık çentik tutulabilir; kapalıyken sabitlemenin anlamı yok.
        pinned &= State == NotchState.Expanded;
        if (IsPinned == pinned)
            return;

        IsPinned = pinned;
        PinnedChanged?.Invoke(this, EventArgs.Empty);

        // Sabit kalkarken fare zaten dışarıdaysa her zamanki gecikmeyle kapansın.
        if (!pinned && State == NotchState.Expanded && !IsMouseOver)
            StartMouseLeaveTimer();
    }

    public void OnClick()
    {
        // Seçici açıkken çentiğe tıklamak onu kapatıp seçiciyi yetim bırakmasın.
        if (State == NotchState.Expanded && IsHeld)
            return;

        // "Üzerine gelince" kipinde açık çentiğin boş alanına tıklamak çentiği kapatmaz (yalnız iğneliyken kapatır).
        if (State == NotchState.Expanded && !NotchOpenPolicy.ClickShouldCloseExpanded(OpenOnHover, IsPinned))
            return;

        _autoPeekTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _mouseLeaveTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        SetState(NotchStateTransitions.Transition(State, NotchTrigger.Click));
    }

    /// <summary>Açık ya da ipucu durumundaki çentiği doğrudan kapatır (Esc, kısayol, arama kapanışı).</summary>
    public void Collapse()
    {
        if (State == NotchState.Expanded && IsHeld)
            return;

        _autoPeekTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _mouseLeaveTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _hoverOpenTimer?.Dispose();
        _hoverOpenTimer = null;
        SetState(NotchState.Collapsed);
    }

    public void OnTrackChanged()
    {
        if (State == NotchState.Collapsed)
        {
            SetState(NotchStateTransitions.Transition(State, NotchTrigger.TrackChanged));
            ResetAutoPeekTimer();
        }
        else if (State == NotchState.Peek && !IsMouseOver)
        {
            ResetAutoPeekTimer();
        }
    }

    private void ResetAutoPeekTimer()
    {
        _autoPeekTimer?.Dispose();
        _autoPeekTimer = _timeProvider.CreateTimer(
            _ => OnAutoPeekTimeout(),
            null,
            TimeSpan.FromSeconds(3),
            Timeout.InfiniteTimeSpan);
    }

    public void OnAutoPeekTimeout()
    {
        if (State == NotchState.Peek && !IsMouseOver)
            SetState(NotchStateTransitions.Transition(State, NotchTrigger.AutoPeekTimeout));
    }

    public void OnMouseLeaveTimeout()
    {
        if (State == NotchState.Expanded && !IsMouseOver && !IsPinned && !IsHeld)
            SetState(NotchStateTransitions.Transition(State, NotchTrigger.MouseLeaveDelayTimeout));
    }

    private void SetState(NotchState newState)
    {
        if (State == newState)
            return;

        State = newState;
        if (State != NotchState.Expanded)
            SetPinned(false);
        StateChanged?.Invoke(this, State);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _autoPeekTimer?.Dispose();
        _mouseLeaveTimer?.Dispose();
        _hoverOpenTimer?.Dispose();
        _autoPeekTimer = null;
        _mouseLeaveTimer = null;
        _hoverOpenTimer = null;
    }
}
