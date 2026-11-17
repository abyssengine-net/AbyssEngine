namespace Abyss.Core;

/// <summary>How long a date is written: what <see cref="Localization.FormatDate"/> and a string's <c>{day:date long}</c> ask for.</summary>
public enum DateLength
{
    /// <summary>Numbers alone: <c>12/31/26</c>, <c>31.12.26</c>.</summary>
    Short,

    /// <summary>A short month: <c>Dec 31, 2026</c>, <c>31 дек. 2026 г.</c>; what <c>{day:date}</c> is.</summary>
    Medium,

    /// <summary>The month's name: <c>December 31, 2026</c>.</summary>
    Long,

    /// <summary>The weekday and the month's name: <c>Thursday, December 31, 2026</c>.</summary>
    Full,
}

/// <summary>How a length of time is written: what <see cref="Localization.FormatDuration"/> and a string's <c>{left:duration}</c> and <c>{left:timer}</c> ask for.</summary>
public enum DurationStyle
{
    /// <summary>Its two largest units of days, hours, minutes and seconds: <c>2 hr, 5 min</c>, <c>2 ч 5 мин</c>.</summary>
    Units,

    /// <summary>A timer: <c>2:05:30</c>, or <c>5:30</c> under an hour.</summary>
    Timer,
}

/// <summary>How long a relative time is written: what <see cref="Localization.FormatRelative(TimeSpan, RelativeStyle)"/> and a string's <c>{seen:relative}</c> and <c>{seen:relative-short}</c> ask for.</summary>
public enum RelativeStyle
{
    /// <summary>Its unit's whole name: <c>5 minutes ago</c>, <c>in 3 hours</c>.</summary>
    Long,

    /// <summary>Its unit's short name: <c>5 min. ago</c>, <c>in 3 hr.</c>.</summary>
    Short,
}
