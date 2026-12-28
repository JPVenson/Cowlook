namespace Cowlook.Core.Calendar;

/// <summary>Joins the objects of a calendar into one file that every calendar program reads.</summary>
public interface ICalendarFileWriter
{
    /// <param name="objects">The text of each object as the server stores it. What cannot be read is left out.</param>
    /// <returns>How many objects are in the file.</returns>
    Task<int> WriteAsync(Stream target, string name, IAsyncEnumerable<string> objects, CancellationToken cancellationToken);
}
