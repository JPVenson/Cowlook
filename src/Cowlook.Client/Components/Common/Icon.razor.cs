using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

public sealed partial class Icon
{
    [Parameter, EditorRequired] public string Name { get; set; } = string.Empty;

    private string PathData => Name switch
    {
        "menu" => "M3 5h18M3 12h18M3 19h18",
        "search" => "M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0Zm-2 5 6 6",
        "close" => "M5 5l14 14M5 19 19 5",
        "compose" => "M11 4H5a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2h13a2 2 0 0 0 2-2v-6M18 2l4 4-11 11-5 1 1-5Z",
        "reply" => "M9 5 2 11l7 6v-4c6 0 9 1 12 6 0-8-4-11-12-11Z",
        "forward" => "m15 5 7 6-7 6v-4c-6 0-9 1-12 6 0-8 4-11 12-11Z",
        "back" => "M4 12h17M11 5l-7 7 7 7",
        "settings" => "M10 2h4l.7 2.8 2 .9 2.6-1.2 2 3.5-2.1 2.1v3.8l2.1 2.1-2 3.5-2.6-1.2-2 .9L14 22h-4l-.7-2.8-2-.9-2.6 1.2-2-3.5 2.1-2.1v-3.8L2.7 8l2-3.5 2.6 1.2 2-.9ZM15.5 12a3.5 3.5 0 1 1-7 0 3.5 3.5 0 0 1 7 0Z",
        "person" => "M12 12a4.5 4.5 0 1 0 0-9 4.5 4.5 0 0 0 0 9Zm-8 9c.7-4 3.3-6 8-6s7.3 2 8 6",
        "mail" => "M4 5h16q2 0 2 2v10q0 2-2 2H4q-2 0-2-2V7q0-2 2-2Zm-2 2 10 7 10-7",
        "flag" => "M5 22V4c6-5 8 4 15 0v10c-7 4-9-5-15 0",
        "pin" => "m14 3 7 7-3 3-2-2-5 5-1-1 5-5-2-2Z",
        "inbox" => "M2 13 5 4h14l3 9v5q0 2-2 2H4q-2 0-2-2Zm0 0h6l2 3h4l2-3h6",
        "drafts" => "M6 2h8l5 5v13q0 2-2 2H6q-2 0-2-2V4q0-2 2-2Zm7 0v6h6M8 12h7M8 16h4",
        "sent" => "M2 3 22 12 2 21l3-9Zm3 9h16",
        "archive" => "M2 3h20v5H2ZM4 8v12h16V8M9 12h6",
        "trash" => "M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7M14 10v7",
        "junk" => "M8 2h8l6 6v8l-6 6H8l-6-6V8Zm4 5v6m0 4v.1",
        "folder" => "M2 6q0-2 2-2h5l3 3h8q2 0 2 2v9q0 2-2 2H4q-2 0-2-2Z",
        "help" => "M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0ZM9 9.5a3 3 0 1 1 4.2 2.7c-.8.4-1.2 1-1.2 1.8m0 3v.1",
        "exit" => "M11 3H5q-2 0-2 2v14q0 2 2 2h6m-1-9h12l-5-5m5 5-5 5",
        "sort" => "M7 21V3L3 7m4-4 4 4m6-4v18l4-4m-4 4-4-4",
        _ => throw new InvalidOperationException(Name)
    };
}
