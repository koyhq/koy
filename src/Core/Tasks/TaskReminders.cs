namespace Koy.Core.Tasks;

/// <summary>
/// Saatli görev hatırlatmasının saf kararları. Zamanlayıcı yoklamaz: sıradaki vakit (<see cref="NextDue"/>) bulunur,
/// tek zamanlayıcı oraya kurulur. Saat yerel saattir (görevin günü + saati). Yalnız tamamlanmamış ve saati olan
/// görevler hatırlatılır; saatsiz görev hiç hatırlatılmaz.
/// </summary>
public static class TaskReminders
{
    /// <summary>
    /// Vakti bu kadardan fazla geçmiş görev artık hatırlatılmaz (uyku ya da uzun kapalılıktan sonra eski saatler
    /// kart yağmuruna dönmesin); sessizce "hatırlatıldı" sayılır.
    /// </summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(1);

    /// <summary>Görevin hatırlatma vakti; saati yoksa null.</summary>
    public static DateTime? DueAt(TaskItem task) =>
        task.Time is { } time ? task.Day.ToDateTime(time) : null;

    /// <summary>
    /// <paramref name="now"/>'dan sonraki en yakın vakit (tamamlanmamış, saatli, <paramref name="reminded"/> dışı görevler
    /// arasından); yoksa null. Vakti şimdiye eşit ya da geçmiş olanlar <see cref="DueNow"/>'un işidir.
    /// </summary>
    public static DateTime? NextDue(IEnumerable<TaskItem> tasks, DateTime now, IReadOnlySet<(Guid Id, DateTime Due)>? reminded = null)
    {
        DateTime? next = null;
        foreach (var task in tasks)
        {
            if (task.Done || DueAt(task) is not { } due || due <= now || reminded?.Contains((task.Id, due)) == true)
                continue;
            if (next is null || due < next)
                next = due;
        }

        return next;
    }

    /// <summary>
    /// Vakti gelmiş (<c>due &lt;= now</c>) ve henüz hatırlatılmamış görevler, vakit sırasıyla. Çok eskimiş olanlar
    /// (<see cref="StaleAfter"/>) dönmez; çağıran onları da "hatırlatıldı" işaretlemek için <see cref="Overdue"/> kullanır.
    /// </summary>
    public static IReadOnlyList<TaskItem> DueNow(IEnumerable<TaskItem> tasks, DateTime now, IReadOnlySet<(Guid Id, DateTime Due)>? reminded = null) =>
        Overdue(tasks, now, reminded)
            .Where(t => now - DueAt(t)!.Value <= StaleAfter)
            .ToList();

    /// <summary>Vakti geçmiş (ya da gelmiş), tamamlanmamış, hatırlatılmamış bütün görevler (eskimişler dahil), vakit sırasıyla.</summary>
    public static IReadOnlyList<TaskItem> Overdue(IEnumerable<TaskItem> tasks, DateTime now, IReadOnlySet<(Guid Id, DateTime Due)>? reminded = null) =>
        tasks
            .Where(t => !t.Done && DueAt(t) is { } due && due <= now && reminded?.Contains((t.Id, due)) != true)
            .OrderBy(t => DueAt(t))
            .ThenBy(t => t.CreatedAt)
            .ToList();
}

/// <summary>
/// "Hangi görev hatırlatıldı" kaydı (yalnız bellekte; süreç ömrü). Anahtar (kimlik, vakit): saati düzenlenen görev
/// yeni vaktinde yeniden hatırlatılır, aynı vakit ikinci kez çıkmaz. Başlangıç kararı: uygulama açılırken vakti
/// çoktan geçmiş görevler hatırlatılmaz (<see cref="Baseline"/>); açıkken (uyku dahil) vakti gelenler hatırlatılır.
/// </summary>
public sealed class TaskReminderTracker
{
    private readonly HashSet<(Guid Id, DateTime Due)> _reminded = [];

    /// <summary>Açılışta bir kez: o ana dek vakti geçmiş bütün görevleri hatırlatılmış sayar (sessiz).</summary>
    public void Baseline(IEnumerable<TaskItem> tasks, DateTime now)
    {
        foreach (var task in TaskReminders.Overdue(tasks, now))
            _reminded.Add((task.Id, TaskReminders.DueAt(task)!.Value));
    }

    /// <summary>Hatırlatılacakları döndürür ve hatırlatıldı işaretler; eskimişler sessizce işaretlenir, dönmez.</summary>
    public IReadOnlyList<TaskItem> TakeDue(IReadOnlyCollection<TaskItem> tasks, DateTime now)
    {
        var due = TaskReminders.DueNow(tasks, now, _reminded);
        foreach (var task in TaskReminders.Overdue(tasks, now, _reminded))
            _reminded.Add((task.Id, TaskReminders.DueAt(task)!.Value));

        // Silinen görevlerin kayıtları birikmesin.
        var live = tasks.Select(t => t.Id).ToHashSet();
        _reminded.RemoveWhere(r => !live.Contains(r.Id));
        return due;
    }

    /// <summary>Sıradaki hatırlatma vakti (zamanlayıcının kurulacağı an); yoksa null (zamanlayıcı kurulmaz).</summary>
    public DateTime? NextDue(IEnumerable<TaskItem> tasks, DateTime now) =>
        TaskReminders.NextDue(tasks, now, _reminded);
}
