FROM debian:bookworm-slim

RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
        dovecot-imapd dovecot-lmtpd dovecot-managesieved dovecot-sieve \
    && rm -rf /var/lib/apt/lists/*

COPY dovecot.conf users /etc/dovecot/
COPY --chmod=0755 start-dovecot check-dovecot /usr/local/bin/
RUN doveconf -n >/dev/null

# IMAP and ManageSieve are local development services. LMTP and the Postfix
# authentication socket must stay private to the Compose network.
EXPOSE 143 4190 24 12345
HEALTHCHECK --interval=10s --timeout=5s --start-period=10s --retries=5 CMD ["/usr/local/bin/check-dovecot"]
ENTRYPOINT ["/usr/local/bin/start-dovecot"]
