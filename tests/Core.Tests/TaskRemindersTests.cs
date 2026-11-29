using Koy.Core.Tasks;

namespace Koy.Core.Tests;

public sealed class TaskRemindersTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0);

    private static TaskItem T(string time, bool done = false, int dayOffset = 0, string title = "t") =>
        new(Guid.NewGuid(), title, DateOnly.FromDateTime(Now).AddDays(dayOffset), TimeOnly.Parse(time, System.Globalization.CultureInfo.InvariantCulture), done, DateTimeOffset.Now);

    private static TaskItem NoTime() =>
        new(Guid.NewGuid(), "x", DateOnly.FromDateTime(Now), null, false, DateTimeOffset.Now);

    [Fact]
    public void NextDue_PicksEarliestFutureOpenTimedTask()
    {
        var tasks = new[] { T("15:00"), T("13:30"), T("11:00"), T("12:30", done: true), NoTime() };
        Assert.Equal(new DateTime(2026, 11, 28, 13, 30, 0), TaskReminders.NextDue(tasks, Now));
    }

    [Fact]
    public void NextDue_IsNullWhenNothingQualifies()
    {
        Assert.Null(TaskReminders.NextDue([], Now));
        Assert.Null(TaskReminders.NextDue([NoTime(), T("13:00", done: true), T("11:59")], Now));
    }

    [Fact]
    public void NextDue_ConsidersFutureDays()
    {
        Assert.Equal(new DateTime(2026, 11, 30, 9, 0, 0), TaskReminders.NextDue([T("09:00", dayOffset: 2)], Now));
    }

    [Fact]
    public void NextDue_SkipsRemindedEntries()
    {
        var a = T("13:00");
        var b = T("14:00");
        var reminded = new HashSet<(Guid Id, DateTime Due)> { (a.Id, TaskReminders.DueAt(a)!.Value) };
        Assert.Equal(new DateTime(2026, 11, 28, 14, 0, 0), TaskReminders.NextDue([a, b], Now, reminded));
    }

    [Fact]
    public void DueNow_ReturnsOpenTimedTasksAtOrBeforeNowInOrder()
    {
        var late = T("11:50", title: "late");
        var exact = T("12:00", title: "exact");
        var tasks = new[] { exact, T("12:01"), T("11:55", done: true), NoTime(), late };
        var due = TaskReminders.DueNow(tasks, Now);
        Assert.Equal(["late", "exact"], due.Select(t => t.Title));
    }

    [Fact]
    public void DueNow_DropsStaleTasks()
    {
        Assert.Empty(TaskReminders.DueNow([T("10:30")], Now));
        Assert.Single(TaskReminders.DueNow([T("11:00")], Now));
    }

    [Fact]
    public void Tracker_RemindsOnceOnly()
    {
        var tracker = new TaskReminderTracker();
        var task = T("12:00");
        Assert.Single(tracker.TakeDue([task], Now));
        Assert.Empty(tracker.TakeDue([task], Now.AddMinutes(1)));
    }

    [Fact]
    public void Tracker_BaselineSilencesAlreadyOverdueButNotLaterTasks()
    {
        var tracker = new TaskReminderTracker();
        var overdue = T("09:00");
        var upcoming = T("12:30");
        tracker.Baseline([overdue, upcoming], Now);

        Assert.Empty(tracker.TakeDue([overdue, upcoming], Now));
        Assert.Equal(new DateTime(2026, 11, 28, 12, 30, 0), tracker.NextDue([overdue, upcoming], Now));
        Assert.Equal([upcoming.Id], tracker.TakeDue([overdue, upcoming], Now.AddMinutes(30)).Select(t => t.Id));
    }

    [Fact]
    public void Tracker_EditedTimeRemindsAgain()
    {
        var tracker = new TaskReminderTracker();
        var task = T("12:00");
        Assert.Single(tracker.TakeDue([task], Now));

        var moved = task with { Time = new TimeOnly(13, 0) };
        Assert.Equal(new DateTime(2026, 11, 28, 13, 0, 0), tracker.NextDue([moved], Now));
        Assert.Single(tracker.TakeDue([moved], Now.AddHours(1)));
    }

    [Fact]
    public void Tracker_StaleTasksAreSilencedNotReturned()
    {
        var tracker = new TaskReminderTracker();
        var stale = T("08:00");
        Assert.Empty(tracker.TakeDue([stale], Now));
        Assert.Null(tracker.NextDue([stale], Now));
    }

    [Fact]
    public void Tracker_CompletedTaskNeverReminds()
    {
        var tracker = new TaskReminderTracker();
        var done = T("12:00", done: true);
        Assert.Empty(tracker.TakeDue([done], Now));
        Assert.Null(tracker.NextDue([done], Now.AddHours(-1)));
    }
}
