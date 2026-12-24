# Build from the services folder: docker build -f network/selfhosted/Dockerfile .
FROM node:26-alpine
WORKDIR /app
# The picture, signature and text code is the storage service's. Nothing is installed: Node.js runs TypeScript and has SQLite.
COPY storage/cloudflare-d1/src/png.ts storage/cloudflare-d1/src/sign.ts storage/cloudflare-d1/src/text.ts storage/cloudflare-d1/src/
COPY network/package.json network/
COPY network/src network/src
COPY network/adapters network/adapters
COPY network/migrations network/migrations
COPY network/selfhosted network/selfhosted
RUN mkdir /data && chown node:node /data
USER node
ENV DATABASE_URL=/data/network.db PORT=8080 NODE_NO_WARNINGS=1
VOLUME /data
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=3s CMD wget -q -O /dev/null http://127.0.0.1:8080/ || exit 1
CMD ["node", "network/selfhosted/server.ts"]
