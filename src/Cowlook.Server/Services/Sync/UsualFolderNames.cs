using Cowlook.Core.Mail;

namespace Cowlook.Server.Services.Sync;

/// <summary>
/// What mail programs and providers call the usual folders, for servers that do not say what a folder is for (architecture/04, section 8.3). The
/// names are those the programs create themselves. A word that could just as well be a folder of somebody's own is not among them.
/// </summary>
internal static class UsualFolderNames
{
    /// <summary>The first name of each role is the one cowlook creates.</summary>
    private static readonly Dictionary<string, string[]> Names = new(StringComparer.Ordinal)
    {
        [FolderRoles.Snoozed] = ["Snoozed"],
        [FolderRoles.Drafts] =
        [
            "Drafts", "Draft", "Entwürfe", "Entwurf", "Brouillons", "Brouillon", "Borradores", "Borrador", "Bozze", "Rascunhos", "Rascunho", "Concepten", "Kladder", "Utkast", "Luonnokset", "Koncepty", "Rozpracované",
            "Rozepsané", "Kopie robocze", "Szkice", "Piszkozatok", "Ciorne", "Skice", "Osnutki", "Πρόχειρα", "Черновики", "Чернетки", "Чернови", "Taslaklar", "下書き", "草稿", "草稿箱", "草稿夹", "임시보관함", "임시 보관함"
        ],
        [FolderRoles.Sent] =
        [
            "Sent", "Sent Items", "Sent Messages", "Sent Mail", "Gesendet", "Gesendete Objekte", "Gesendete Elemente", "Gesendete Nachrichten", "Gesendete E-Mails", "Envoyés", "Éléments envoyés", "Messages envoyés",
            "Courrier envoyé", "Enviados", "Elementos enviados", "Mensajes enviados", "Correo enviado", "Inviata", "Inviati", "Posta inviata", "Messaggi inviati", "Itens enviados", "Mensagens enviadas", "Verzonden",
            "Verzonden items", "Verzonden berichten", "Sendt", "Sendt post", "Sendte elementer", "Sendte emner", "Sendte meddelelser", "Skickat", "Skickade", "Skickade objekt", "Skickade meddelanden", "Lähetetyt",
            "Lähetetyt kohteet", "Lähetetyt viestit", "Odeslané", "Odeslaná pošta", "Odoslané", "Odoslaná pošta", "Wysłane", "Elementy wysłane", "Elküldött", "Elküldött elemek", "Elküldött üzenetek", "Trimise",
            "Elemente trimise", "Poslano", "Poslane stavke", "Απεσταλμένα", "Отправленные", "Надіслані", "Изпратени", "Gönderilmiş", "Gönderilenler", "Gönderilmiş Öğeler", "送信済み", "送信済みアイテム", "送信済みメール",
            "已发送", "已发送邮件", "已發送", "寄件備份", "보낸편지함", "보낸 편지함"
        ],
        [FolderRoles.Archive] = ["Archive", "Archives", "Archiv", "Archivio", "Archivo", "Arquivo", "Archief", "Arkiv", "Arkisto", "Archiwum", "Archívum", "Arhivă", "Arhiva", "Αρχείο", "Архив", "Архів", "Arşiv", "アーカイブ", "归档", "存档", "封存"],
        [FolderRoles.Junk] =
        [
            "Junk", "Spam", "Junk E-Mail", "Junk Mail", "Bulk Mail", "Spamverdacht", "Unerwünscht", "Unerwünschte Werbung", "Courrier indésirable", "Indésirables", "Pourriel", "Correo no deseado", "Posta indesiderata",
            "Lixo eletrônico", "Lixo eletrónico", "Correio eletrônico não solicitado", "Ongewenst", "Ongewenste e-mail", "Uønsket post", "Uønsket mail", "Søppelpost", "Skräppost", "Roskaposti", "Nevyžádaná pošta",
            "Nevyžiadaná pošta", "Wiadomości-śmieci", "Levélszemét", "Mesaje nedorite", "Neželjena pošta", "Neželena pošta", "Ανεπιθύμητη αλληλογραφία", "Спам", "Нежелательная почта", "Небажана пошта", "Önemsiz E-posta",
            "İstenmeyen E-posta", "迷惑メール", "垃圾邮件", "垃圾郵件", "스팸메일함", "스팸함", "정크 메일"
        ],
        [FolderRoles.Trash] =
        [
            "Trash", "Deleted Items", "Deleted Messages", "Deleted", "Papierkorb", "Gelöschte Objekte", "Gelöschte Elemente", "Gelöschte Nachrichten", "Gelöscht", "Corbeille", "Éléments supprimés", "Messages supprimés",
            "Papelera", "Elementos eliminados", "Mensajes eliminados", "Cestino", "Posta eliminata", "Messaggi eliminati", "Lixeira", "Lixo", "Itens excluídos", "Itens eliminados", "Prullenbak", "Verwijderde items",
            "Verwijderde berichten", "Papirkurv", "Slettet post", "Slettede elementer", "Slettede meddelelser", "Papperskorgen", "Borttaget", "Borttagna objekt", "Roskakori", "Poistetut", "Poistetut kohteet",
            "Koš", "Odstraněná pošta", "Odstránená pošta", "Kosz", "Elementy usunięte", "Lomtár", "Törölt elemek", "Coș de gunoi", "Elemente șterse", "Smeće", "Izbrisane stavke", "Κάδος απορριμμάτων", "Διαγραμμένα",
            "Корзина", "Удаленные", "Удалённые", "Кошик", "Видалені", "Кошче", "Çöp Kutusu", "Silinmiş Öğeler", "ごみ箱", "ゴミ箱", "削除済みアイテム", "已删除", "已删除邮件", "废纸篓", "垃圾桶", "刪除的郵件", "휴지통", "지운편지함"
        ]
    };

    /// <summary>For each role what a name is worth. The smallest number is the best one.</summary>
    private static readonly Dictionary<string, Dictionary<string, int>> Ranks = Names.ToDictionary(entry => entry.Key,
        entry => entry.Value.Select(KeyOf).Distinct(StringComparer.Ordinal).Index().ToDictionary(name => name.Item, name => name.Index, StringComparer.Ordinal), StringComparer.Ordinal);

    /// <returns>Null if folders of this role are not called like that.</returns>
    public static int? RankOf(string role, string name) => Ranks.TryGetValue(role, out var ranks) && ranks.TryGetValue(KeyOf(name), out var rank) ? rank : null;

    /// <summary>Without case, accents, spaces and hyphens, which programs do not agree about.</summary>
    private static string KeyOf(string name) => string.Concat(SearchText.Fold(name).Where(char.IsLetterOrDigit));
}
