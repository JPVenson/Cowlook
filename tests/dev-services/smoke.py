"""Exercise the local WP-003 stack. Only the seeded Bob mailbox receives messages."""

import base64
import imaplib
import smtplib
import socket
import time
import uuid
from email.message import EmailMessage
from http.client import HTTPConnection
from xml.etree import ElementTree

HOST = "127.0.0.1"
ALICE = "alice@example.test"
BOB = "bob@example.test"
WILDCARD = "wildcard@dev.test"
PASSWORD = "cowlook-dev-only"
TIMEOUT = 10


def require(condition, description):
    if not condition:
        raise RuntimeError(description)


def check_http():
    admin = HTTPConnection(HOST, 8081, timeout=TIMEOUT)
    try:
        admin.request("GET", "/misc/ping")
        response = admin.getresponse()
        require(response.status == 200 and response.read().strip() == b"PING",
                f"pgAdmin ping failed (HTTP {response.status})")
    finally:
        admin.close()

    dav = HTTPConnection(HOST, 5232, timeout=TIMEOUT)
    try:
        credentials = base64.b64encode(f"{ALICE}:{PASSWORD}".encode()).decode()
        dav.request("PROPFIND", "/", headers={
            "Authorization": f"Basic {credentials}",
            "Depth": "0",
            "Content-Length": "0",
        })
        response = dav.getresponse()
        require(response.status == 207, f"Radicale PROPFIND failed (HTTP {response.status})")
        root = ElementTree.fromstring(response.read())
        require(root.tag == "{DAV:}multistatus" and root.find("{DAV:}response") is not None,
                "Radicale returned no DAV resource")
    finally:
        dav.close()
    print("pgAdmin and authenticated DAV checks passed.")


def sieve_response(stream, operation):
    lines = []
    while True:
        line = stream.readline(65536)
        require(line.endswith(b"\r\n"), f"Invalid ManageSieve response during {operation}")
        status = line.split(maxsplit=1)[0].upper()
        if status == b"OK":
            return lines
        require(status not in (b"NO", b"BYE"), f"ManageSieve rejected {operation}")
        lines.append(line.upper())


def check_sieve():
    with socket.create_connection((HOST, 14190), timeout=TIMEOUT) as connection:
        with connection.makefile("rb") as stream:
            greeting = sieve_response(stream, "greeting")
            require(any(row.startswith(b'"SASL"') and b"PLAIN" in row for row in greeting),
                    "Local ManageSieve does not advertise SASL PLAIN")
            auth = base64.b64encode(f"\0{ALICE}\0{PASSWORD}".encode())
            connection.sendall(b'AUTHENTICATE "PLAIN" "' + auth + b'"\r\n')
            sieve_response(stream, "authentication")
            connection.sendall(b"CAPABILITY\r\n")
            capabilities = sieve_response(stream, "CAPABILITY")
            require(any(row.startswith(b'"SIEVE"') and b"FILEINTO" in row for row in capabilities),
                    "ManageSieve does not advertise fileinto")
            connection.sendall(b"LOGOUT\r\n")
            sieve_response(stream, "logout")
    print("Authenticated ManageSieve capabilities passed.")


def check_sender_refusal():
    with smtplib.SMTP(HOST, 3025, local_hostname="localhost", timeout=TIMEOUT) as smtp:
        smtp.login(ALICE, PASSWORD)
        code, _ = smtp.mail(BOB)
        if code == 250:
            # Postfix can defer sender checks to RCPT. Never send DATA for this probe.
            code, _ = smtp.rcpt(BOB)
        require(500 <= code < 600, f"Expected sender refusal for Alice using Bob's address, got {code}")
    print("Postfix rejected another mailbox's sender address.")


def send(login, sender, message_id):
    message = EmailMessage()
    message["Message-ID"] = message_id
    message["From"] = sender
    message["To"] = BOB
    message["Subject"] = "cowlook development delivery check"
    message.set_content("This synthetic message checks local SMTP to IMAP delivery.")
    with smtplib.SMTP(HOST, 3025, local_hostname="localhost", timeout=TIMEOUT) as smtp:
        smtp.login(login, PASSWORD)
        smtp.send_message(message, from_addr=sender, to_addrs=[BOB])


def imap_ok(result, operation):
    status, data = result
    require(status == "OK", f"IMAP {operation} failed")
    return data


def check_delivery():
    for address in (ALICE, WILDCARD):
        with imaplib.IMAP4(HOST, 1143, timeout=TIMEOUT) as mailbox:
            mailbox.login(address, PASSWORD)
            count = imap_ok(mailbox.select("INBOX", readonly=True), "EXAMINE")
            if address == ALICE:
                require(int(count[0]) > 0, "Alice's INBOX has no seed messages")
    print("IMAP login and seeded INBOX checks passed.")

    with imaplib.IMAP4(HOST, 1143, timeout=TIMEOUT) as mailbox:
        mailbox.login(BOB, PASSWORD)
        shared = "Shared/alice@example.test/INBOX"
        rights = imap_ok(mailbox.myrights(shared), "MYRIGHTS")[0].split()[-1]
        require(set(rights) == set(b"lr"), "Bob should have only lookup and read rights on Alice's INBOX")
        imap_ok(mailbox.select(shared, readonly=True), "EXAMINE shared")
        print("Bob has read-only access to Alice's shared INBOX.")
        capabilities = imap_ok(mailbox.capability(), "CAPABILITY")[0].split()
        require(b"UIDPLUS" in capabilities, "UIDPLUS needed for safe test cleanup")
        imap_ok(mailbox.select("INBOX"), "SELECT")
        for login, sender in ((ALICE, ALICE), (WILDCARD, f"smoke-{uuid.uuid4().hex}@dev.test")):
            message_id = f"<{uuid.uuid4().hex}@example.test>"
            send(login, sender, message_id)
            deadline = time.monotonic() + 30
            while True:
                mailbox.noop()
                result = mailbox.uid("SEARCH", None, "HEADER", "Message-ID", f'"{message_id}"')
                uids = imap_ok(result, "UID SEARCH")[0].split()
                if uids:
                    break
                require(time.monotonic() < deadline, f"Bob did not receive the message from {login}")
                time.sleep(0.5)

            # A plain EXPUNGE could also erase unrelated messages already marked deleted.
            targets = b",".join(uids)
            imap_ok(mailbox.uid("STORE", targets, "+FLAGS.SILENT", r"(\Deleted)"), "UID STORE")
            imap_ok(mailbox.uid("EXPUNGE", targets), "UID EXPUNGE")
            require(len(uids) == 1, f"Duplicate delivery from {login}")
            print(f"Local delivery from {login} to Bob passed.")


if __name__ == "__main__":
    check_http()
    check_sieve()
    check_sender_refusal()
    check_delivery()
