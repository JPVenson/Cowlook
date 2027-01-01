require ["mailbox","fileinto","imap4flags","regex","reject","body","vacation","date","relational","variables"];
if anyof (header :contains "subject" "Rechnung", address :is "from" "billing@shop.example") {
    fileinto :create "INBOX/Rechnungen";
    stop;
}
if allof (address :contains "from" "@firma.example", not header :contains "subject" "Newsletter", not header :contains "List-Id" "firma") {
    addflag "\\Flagged";
    keep;
}
if allof (size :over 5000K, address :contains ["to", "cc"] "verteiler") {
    fileinto :create "Entwürfe & Größe/Übergroß";
}
if allof (header :matches "subject" "*Gewinn*") {
    discard;
}
if allof (header :regex :comparator "i;octet" "subject" "^\\[ticket-[0-9]+\\]") {
    fileinto :create "Tickets";
}
if allof (address :is "from" "stalker@example.net") {
    reject text:
Bitte nicht mehr schreiben.
Danke.
.
;
}
if allof (address :is "to" "support@rig.test", not size :under 1K) {
    redirect "team@example.net";
    keep;
}
if allof (body :text :contains "build passed") {
    addflag "\\Seen";
    fileinto :create "CI";
    fileinto :create "Archive";
    stop;
}
if allof (header :contains "subject" "Projekt") {
    addflag "$label1";
}
    fileinto :create "Kopien";
    keep;
if allof ( not exists ["list-help", "list-unsubscribe", "list-subscribe", "list-owner", "list-post", "list-archive", "list-id", "Mailing-List"], not header :comparator "i;ascii-casemap" :is "Precedence" ["list", "bulk", "junk"], not header :comparator "i;ascii-casemap" :matches "To" "Multiple recipients of*", currentdate :value "ge" "date" "2026-12-31", currentdate :value "le" "date" "2027-01-14" ) { if header :matches "Subject" "*" { set "subject" "${1}"; } vacation :days 3 :subject "Abwesend: ${subject}" :addresses ["sogo@rig.test", "info@rig.test"] text:
Ich bin im Urlaub.
..
Bis bald "Anna" ${nichts}
.
;
}
redirect "privat@example.net";
redirect "zweit@example.net";
keep;
