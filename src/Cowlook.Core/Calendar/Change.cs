namespace Cowlook.Core.Calendar;

/// <summary>
/// One field of a patch. A patch member of type <c>Change&lt;T&gt;?</c> that is null leaves the field alone;
/// <c>new(null)</c> clears it.
/// </summary>
public readonly record struct Change<T>(T Value)
{
    public static implicit operator Change<T>(T value) => new(value);
}
