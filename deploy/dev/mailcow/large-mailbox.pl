#!/usr/bin/perl
# Runs in mailcow's Dovecot container. Writes generated messages straight into a Maildir, because delivering 50,000 of
# them would take hours. The same number always gives the same mailbox. Nothing in it comes from real mail.
use strict; use warnings; use POSIX qw(strftime);
my ($maildir, $count, $address) = @ARGV;
die "usage: large-mailbox.pl <maildir> <count> <address>\n" unless $address;
srand 20261227;

my @first = qw(Nora Leo Jules Mira Alex Tess Eli Priya Owen Marisol Theo Ada Samir Lina Harper Milo Zoé Jürgen Åsa Łukasz);
my @last  = qw(Fischer Ortiz Martin Chen Morgan Bell Wang Nair Brooks Vega Grant Kim Patel Weber Cole Müller Sørensen Nowak);
my @topic = ('Plans for the garden', 'Minutes of the meeting', 'Invoice for the prints', 'Train to the coast', 'Rehearsal on Tuesday',
    'Keys for the studio', 'Übersicht der Termine', 'Book club: next title', 'Photos from the walk', 'Question about the order');
my @text  = ('Thank you for the quick answer.', 'The room is free from ten o\'clock.', 'I attach the list we talked about.',
    'Could you have a look at the second page?', 'We meet at the footbridge.', 'Das passt gut, bis dann.', 'The delivery is late by two days.');
sub encoded { my $t = shift; return $t if $t !~ /[^\x20-\x7e]/; require MIME::Base64; return '=?UTF-8?B?' . MIME::Base64::encode_base64($t, '') . '?=' }

mkdir "$maildir/$_" for ('', qw(cur new tmp));
my $end = 1798329600;               # 2026-12-27 00:00 UTC
my $span = 3 * 365 * 86400;
my @thread;                         # the last message id and subject of each running conversation
for my $n (1 .. $count) {
    my $time = $end - $span + int($span * $n / $count) + int(rand 600);
    my ($f, $l) = ($first[rand @first], $last[rand @last]);
    my $id = sprintf '%08d.%d@generated.example', $n, $time;
    my $slot = int(rand 400);
    my ($subject, $reply) = ('', '');
    if ($thread[$slot] && rand() < 0.55) {
        $subject = $thread[$slot]{subject}; $subject = "Re: $subject" unless $subject =~ /^Re: /;
        $reply = "In-Reply-To: <$thread[$slot]{id}>\r\nReferences: <$thread[$slot]{id}>\r\n";
    } else { $subject = $topic[rand @topic] . ($n % 7 ? '' : " ($n)") }
    $thread[$slot] = { id => $id, subject => $subject };
    (my $local = lc "$f.$l") =~ s/[^a-z.]//g;
    my $plain = join "\r\n\r\n", map { $text[rand @text] } 1 .. 1 + rand 6;
    my $kind = rand();
    my ($type, $body) = ("text/plain; charset=utf-8\r\nContent-Transfer-Encoding: 8bit", "$plain\r\n");
    if ($kind < 0.5) {
        my $b = "part$n";
        (my $html = $plain) =~ s/\r\n\r\n/<\/p><p>/g;
        ($type, $body) = ("multipart/alternative; boundary=\"$b\"",
            "--$b\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n$plain\r\n"
          . "--$b\r\nContent-Type: text/html; charset=utf-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n<html><body><p>$html</p></body></html>\r\n--$b--\r\n");
    } elsif ($kind < 0.6) {
        my $b = "mixed$n";
        ($type, $body) = ("multipart/mixed; boundary=\"$b\"",
            "--$b\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n$plain\r\n"
          . "--$b\r\nContent-Type: text/csv; name=\"list-$n.csv\"\r\nContent-Disposition: attachment; filename=\"list-$n.csv\"\r\n\r\n"
          . join('', map { "$_;" . int(rand 1000) . "\r\n" } 1 .. 5 + rand 60) . "--$b--\r\n");
    }
    my $mail = 'From: ' . encoded("$f $l") . " <$local\@generated.example>\r\nTo: <$address>\r\nSubject: " . encoded($subject)
        . "\r\nDate: " . strftime('%a, %d %b %Y %H:%M:%S +0000', gmtime $time) . "\r\nMessage-ID: <$id>\r\n$reply"
        . "MIME-Version: 1.0\r\nContent-Type: $type\r\n\r\n$body";
    my $size = length $mail;
    # Most old mail has been read, the newest thousand only in part.
    my $flags = ($n < $count - 1000 ? rand() < 0.97 : rand() < 0.6) ? 'S' : '';
    $flags = "F$flags" if rand() < 0.02;
    my $file = "$maildir/cur/$time.M${n}P1.rig,S=$size,W=$size:2,$flags";
    open my $out, '>:raw', $file or die "$file: $!"; print $out $mail; close $out;
    utime $time, $time, $file;
}
