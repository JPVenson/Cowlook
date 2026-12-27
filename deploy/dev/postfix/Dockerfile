FROM debian:bookworm-slim

RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends postfix \
    && rm -rf /var/lib/apt/lists/*

COPY main.cf mailboxes sender-logins /etc/postfix/

# Container DNS must be available for the Dovecot auth and LMTP connections.
RUN postconf -F smtp/inet/chroot=n lmtp/unix/chroot=n \
    && postconf -M 'postlog/unix-dgram=postlog unix-dgram n - n - 1 postlogd' \
    && postconf -a | grep -Fx dovecot \
    && postconf -m | grep -Fx regexp \
    && postconf -m | grep -Fx texthash

COPY check-smtp.sh /usr/local/bin/
HEALTHCHECK --interval=5s --timeout=4s --start-period=10s --retries=12 \
    CMD ["bash", "/usr/local/bin/check-smtp.sh"]

EXPOSE 25
CMD ["postfix", "start-fg"]
