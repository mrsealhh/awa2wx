using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PigDeskMini;

// Legacy PigDesk desktop/Android `prototype.json` migration.
// The upstream Club/Pig/Sleep schedules use a few .NET-specific shapes, so we deserialize
// into dedicated DTOs and convert them into the mini program's compact model.
public sealed class LegacyItem
{
    public int Type { get; set; }
    public string Title { get; set; } = "";
    public DateTime When { get; set; }
    public decimal Cost { get; set; }
    public int Minutes { get; set; }
    public string Category { get; set; } = "";
    public long Seconds { get; set; }
    public decimal EstimatedPay { get; set; }
    public bool IsNap { get; set; }
    public string? MealId { get; set; }
    public string? Id { get; set; }
}

public sealed class LegacySleepRequest
{
    public DateTimeOffset Started { get; set; }
    public bool Nap { get; set; }
    public int Minutes { get; set; }
    public bool Notified { get; set; }
}

public sealed class LegacySleepSchedule
{
    public bool Remind { get; set; } = true;
    public bool Notify { get; set; } = true;
    public TimeOnly Reminder { get; set; } = new TimeOnly(23, 0);
    public string? NextReminder { get; set; }
    public int NapMinutes { get; set; } = 20;
    public LegacySleepRequest? Pending { get; set; }
}

public sealed class LegacyDailyStamp
{
    public string Day { get; set; } = "";
    public int Task { get; set; }
}

public sealed class LegacyPig
{
    public string Name { get; set; } = "小猪";
    public List<LegacyDailyStamp> Stamps { get; set; } = new List<LegacyDailyStamp>();
    public bool Imported { get; set; }
    public int FeedCount { get; set; }
    public int FoodAfterMeal { get; set; } = 55;
    public DateTime LastMeal { get; set; }
    public bool ReactionTips { get; set; } = true;
}

public sealed class LegacyTimer
{
    public bool Rest { get; set; }
    public string Task { get; set; } = "";
    public bool Paused { get; set; }
    public string? Spent { get; set; }
    public DateTimeOffset Saved { get; set; }
}

public sealed class LegacyClub
{
    public string Name { get; set; } = "";
    public DateTime Joined { get; set; }
    public string Number { get; set; } = "";
    public List<string> Menu { get; set; } = new List<string>();
    public List<LegacyItem> Entries { get; set; } = new List<LegacyItem>();
    public LegacySleepSchedule? Sleep { get; set; }
    public LegacyPig? Pig { get; set; }
    public decimal HourlyRate { get; set; }
    public int Minutes { get; set; } = 25;
    public bool AvoidRepeats { get; set; } = true;
    public bool HideHallAmounts { get; set; }
    public bool NotifyFocus { get; set; } = true;
    public bool ReduceMotion { get; set; }
    public bool DarkMode { get; set; }
    public LegacyTimer? ActiveTimer { get; set; }
}

public static class PigImport
{
    public static Club ParseLegacy(string json)
    {
        LegacyClub? source = JsonSerializer.Deserialize<LegacyClub>(json);
        if (source == null) throw new Exception("Legacy save is empty.");
        if (source.Menu == null || source.Menu.Count == 0) throw new Exception("Legacy save has no menu.");

        Club club = new Club();
        club.Name = !string.IsNullOrWhiteSpace(source.Name) ? source.Name : "小猪同学";
        club.Joined = source.Joined.Year >= 1900 ? source.Joined.Date : DateTime.Today;
        club.Number = !string.IsNullOrWhiteSpace(source.Number)
            ? source.Number
            : "FZ-" + ((int)(DateTime.Now.Ticks % 900000) + 100000).ToString();
        club.HourlyRate = source.HourlyRate >= 0m && source.HourlyRate <= MoneyInput.Max ? source.HourlyRate : 0m;
        club.Minutes = source.Minutes >= 1 && source.Minutes <= 120 ? source.Minutes : 25;
        club.AvoidRepeats = source.AvoidRepeats;
        club.HideHallAmounts = source.HideHallAmounts;
        club.NotifyFocus = source.NotifyFocus;
        club.ReduceMotion = source.ReduceMotion;
        club.DarkMode = source.DarkMode;

        club.Menu = new List<string>();
        for (int i = 0; i < source.Menu.Count; i++)
        {
            string dish = source.Menu[i] == null ? "" : source.Menu[i].Trim();
            if (dish.Length > 0 && !club.Menu.Contains(dish)) club.Menu.Add(dish);
        }
        if (club.Menu.Count == 0) throw new Exception("Legacy save has no usable menu entries.");

        club.Entries = new List<Item>();
        if (source.Entries != null)
        {
            for (int i = 0; i < source.Entries.Count; i++)
            {
                LegacyItem? raw = source.Entries[i];
                if (raw == null) continue;
                if (raw.Type < 0 || raw.Type > 4) continue;
                Kind kind = (Kind)raw.Type;
                string title = raw.Title == null ? "" : raw.Title;
                if (title.Length == 0) title = KindInfo.Title(kind);
                if (kind == Kind.Bill && (raw.Cost <= 0m || raw.Cost > MoneyInput.Max)) continue;
                if (kind == Kind.Rest && raw.Seconds <= 0) continue;
                DateTime when = raw.When.Year >= 1900 ? raw.When : DateTime.Now;
                string category = raw.Category == null ? "" : raw.Category;
                if (kind == Kind.Bill && category.Length == 0) category = "其他";
                club.Entries.Add(new Item
                {
                    Id = ParseGuidOrNew(raw.Id),
                    Type = kind,
                    Title = title,
                    When = when,
                    Cost = raw.Cost,
                    Minutes = raw.Minutes,
                    Category = category,
                    Seconds = raw.Seconds,
                    EstimatedPay = raw.EstimatedPay,
                    IsNap = raw.IsNap,
                    MealId = NormalizeGuidText(raw.MealId),
                });
            }
        }
        SortDescending(club.Entries);

        SleepSchedule sleep = new SleepSchedule();
        if (source.Sleep != null)
        {
            LegacySleepSchedule rawSleep = source.Sleep;
            sleep.Remind = rawSleep.Remind;
            sleep.Notify = rawSleep.Notify;
            int minutes = rawSleep.Reminder.Hour * 60 + rawSleep.Reminder.Minute;
            if (minutes == 0 && !rawSleep.Remind) minutes = 23 * 60;
            sleep.ReminderMinutes = minutes;
            sleep.NapMinutes = rawSleep.NapMinutes >= 1 && rawSleep.NapMinutes <= 180 ? rawSleep.NapMinutes : 20;
            if (!string.IsNullOrWhiteSpace(rawSleep.NextReminder))
            {
                DateTime next;
                if (DateTime.TryParse(rawSleep.NextReminder, out next))
                {
                    sleep.HasNextReminder = true;
                    sleep.NextReminder = next;
                }
            }
            if (rawSleep.Pending != null)
            {
                sleep.Pending = new SleepRequest
                {
                    Started = rawSleep.Pending.Started.LocalDateTime,
                    Nap = rawSleep.Pending.Nap,
                    Minutes = rawSleep.Pending.Minutes,
                    Notified = rawSleep.Pending.Notified,
                };
            }
        }
        if (sleep.Pending == null && !sleep.HasNextReminder) sleep.Plan(DateTime.Now);
        else if (sleep.Pending == null && sleep.HasNextReminder && sleep.NextReminder.Year < 1900) sleep.Plan(DateTime.Now);
        club.Sleep = sleep;

        PigProfile pig = new PigProfile();
        if (source.Pig != null)
        {
            LegacyPig rawPig = source.Pig;
            pig.Name = !string.IsNullOrWhiteSpace(rawPig.Name) ? rawPig.Name : "小猪";
            pig.Imported = rawPig.Imported;
            pig.FeedCount = rawPig.FeedCount >= 0 ? rawPig.FeedCount : 0;
            pig.FoodAfterMeal = rawPig.FoodAfterMeal >= 0 && rawPig.FoodAfterMeal <= 100 ? rawPig.FoodAfterMeal : 55;
            pig.LastMeal = rawPig.LastMeal.Year >= 1900 ? rawPig.LastMeal : DateTime.Now;
            pig.ReactionTips = rawPig.ReactionTips;
            if (rawPig.Stamps != null)
            {
                for (int i = 0; i < rawPig.Stamps.Count; i++)
                {
                    LegacyDailyStamp? stamp = rawPig.Stamps[i];
                    if (stamp == null) continue;
                    string? task = MapTask(stamp.Task);
                    if (task == null || string.IsNullOrWhiteSpace(stamp.Day)) continue;
                    string key = stamp.Day + ":" + task;
                    if (!pig.Stamps.Contains(key)) pig.Stamps.Add(key);
                }
            }
        }
        club.Pig = pig;
        if (!club.Pig.Imported) club.Pig.ImportHistory(club.Entries);

        if (source.ActiveTimer != null)
        {
            LegacyTimer rawTimer = source.ActiveTimer;
            TimeSpan spent;
            if (!string.IsNullOrWhiteSpace(rawTimer.Spent) && TimeSpan.TryParse(rawTimer.Spent, out spent))
            {
                int seconds = (int)spent.TotalSeconds;
                if (seconds < 0) seconds = 0;
                club.ActiveTimer = new TimerState
                {
                    Rest = rawTimer.Rest,
                    Task = rawTimer.Task == null ? "" : rawTimer.Task,
                    Paused = rawTimer.Paused,
                    SpentSeconds = seconds,
                    Minutes = club.Minutes,
                    Rate = rawTimer.Rest ? club.HourlyRate : 0m,
                    SavedAt = rawTimer.Saved.LocalDateTime,
                };
            }
        }

        return club;
    }

    private static string? MapTask(int task)
    {
        if (task == 0) return PigProfile.TMeal;
        if (task == 1) return PigProfile.TFocus;
        if (task == 2) return PigProfile.TBill;
        if (task == 3) return PigProfile.TRest;
        if (task == 4) return PigProfile.TPat;
        if (task == 5) return PigProfile.TSleep;
        return null;
    }

    private static Guid ParseGuidOrNew(string? text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            try { return Guid.Parse(text); }
            catch (Exception) { }
        }
        return Guid.NewGuid();
    }

    private static string NormalizeGuidText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        try { return Guid.Parse(text).ToString(); }
        catch (Exception) { return text; }
    }

    private static void SortDescending(List<Item> entries)
    {
        for (int i = 1; i < entries.Count; i++)
        {
            Item current = entries[i];
            int j = i - 1;
            while (j >= 0 && entries[j].When < current.When)
            {
                entries[j + 1] = entries[j];
                j--;
            }
            entries[j + 1] = current;
        }
    }
}
