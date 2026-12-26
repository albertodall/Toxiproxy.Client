# Old releases have no image that current Docker can pull, so build one from the released binary.
FROM debian:stable-slim
ARG URL
ARG SHA256
ADD --checksum=sha256:${SHA256} --chmod=755 ${URL} /toxiproxy
ENTRYPOINT ["/toxiproxy", "-host=0.0.0.0"]
