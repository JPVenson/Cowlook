using System.ComponentModel.DataAnnotations;

namespace Cowlook.Contracts;

/// <summary>One of the six patterns of the editor (architecture/05, section 5.15).</summary>
/// <param name="Type">
/// <c>daily</c>; <c>weekly</c> with <paramref name="DaysOfWeek"/> and <paramref name="FirstDayOfWeek"/>; <c>monthlyOnDay</c> with
/// <paramref name="DayOfMonth"/>; <c>monthlyOnWeekday</c> with <paramref name="Position"/> and one day in <paramref name="DaysOfWeek"/>;
/// <c>yearlyOnDate</c> with <paramref name="Month"/> and <paramref name="DayOfMonth"/>; <c>yearlyOnWeekday</c> with
/// <paramref name="Month"/>, <paramref name="Position"/> and one day in <paramref name="DaysOfWeek"/>.
/// </param>
/// <param name="Interval">Every n-th day, week, month or year.</param>
/// <param name="DaysOfWeek"><c>monday</c> to <c>sunday</c>.</param>
/// <param name="Position"><c>first</c> to <c>fourth</c>, or <c>last</c>.</param>
public sealed record RecurrencePattern(
    [Required, AllowedValues("daily", "weekly", "monthlyOnDay", "monthlyOnWeekday", "yearlyOnDate", "yearlyOnWeekday")] string Type,
    [Range(1, 999)] int Interval = 1,
    [ItemCount(7)] IReadOnlyList<string>? DaysOfWeek = null,
    [AllowedValues("monday", "sunday", "saturday", null)] string? FirstDayOfWeek = null,
    [Range(1, 31)] int? DayOfMonth = null,
    [Range(1, 12)] int? Month = null,
    [AllowedValues("first", "second", "third", "fourth", "last", null)] string? Position = null);
