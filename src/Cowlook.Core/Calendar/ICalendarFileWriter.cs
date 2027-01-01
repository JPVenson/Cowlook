namespace Cowlook.Core.Calendar;

/// <summary>Joins the objects of a calendar into one file that every calendar program reads.</summary>
public interface ICalendarFileWriter
{
    /// <param name="objects">The text of each object as the server stores it.</param>
    /// <param name="leaveOut">Gets each object that cannot be read and so is not in the file. Null if nobody has to know.</param>
    /// <returns>How many objects are in the file.</returns>
    Task<int> WriteAsync(Stream target, string name, IAsyncEnumerable<string> objects, Func<string, Task>? leaveOut, CancellationToken cancellationToken);
}
