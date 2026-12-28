FROM debian:bookworm-slim
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends radicale \
    && rm -rf /var/lib/apt/lists/* \
    && install -d -o radicale -g radicale /var/lib/radicale/collections
COPY config users /etc/radicale/
COPY start-radicale /usr/local/bin/
USER radicale
HEALTHCHECK --interval=5s --timeout=3s --retries=12 CMD ["python3", "-c", "import urllib.request; urllib.request.urlopen(urllib.request.Request('http://127.0.0.1:5232/', method='OPTIONS'),timeout=2)"]
CMD ["start-radicale", "--config", "/etc/radicale/config"]
