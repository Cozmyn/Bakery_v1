# Production/demo frontend image.
# Multi-stage build: install dependencies, run tests/typecheck/build,
# then serve generated static files from Nginx.
#
# IMPORTANT: this Dockerfile is intentionally built from the repository root
# context (see docker-compose.yml: frontend.build.context: .). Some frontend
# guard tests read backend/docs/scripts files with paths like ../../../backend.
# Building from the frontend-only context makes those files unavailable inside
# the build container and causes ENOENT failures.

FROM node:22-bookworm-slim AS build
WORKDIR /app/frontend

ARG VITE_API_BASE_URL=http://localhost:8081
ARG VITE_ENABLE_ENTERPRISE_SSO=false
ARG VITE_DEMO_MODE=false
ARG VITE_DEMO_LABEL=

ENV VITE_API_BASE_URL=${VITE_API_BASE_URL}
ENV VITE_ENABLE_ENTERPRISE_SSO=${VITE_ENABLE_ENTERPRISE_SSO}
ENV VITE_DEMO_MODE=${VITE_DEMO_MODE}
ENV VITE_DEMO_LABEL=${VITE_DEMO_LABEL}
ENV CI=true
ENV npm_config_registry=https://registry.npmjs.org/
ENV npm_config_audit=false
ENV npm_config_fund=false
ENV npm_config_update_notifier=false
ENV npm_config_progress=false
ENV npm_config_loglevel=warn
ENV npm_config_fetch_retries=5
ENV npm_config_fetch_retry_mintimeout=20000
ENV npm_config_fetch_retry_maxtimeout=120000
ENV npm_config_cache=/tmp/.npm-cache
ENV npm_config_prefer_online=true
ENV npm_config_replace_registry_host=always

COPY frontend/package*.json frontend/.npmrc ./
COPY frontend/scripts ./scripts

# Use the npm bundled with the Node image. Updating npm globally inside the
# image adds another network-dependent step and can trigger npm's own
# "Exit handler never called" failure before the app dependencies install.
RUN npm --version \
    && if [ -f package-lock.json ]; then \
         npm ci --include=dev --no-audit --no-fund --progress=false --registry=https://registry.npmjs.org/; \
       else \
         npm install --include=dev --no-audit --no-fund --progress=false --registry=https://registry.npmjs.org/; \
       fi \
    && npm run patch:recharts-vite8

# Copy only frontend build inputs.
COPY frontend/index.html frontend/tsconfig.json frontend/vite.config.ts ./
COPY frontend/src ./src
COPY frontend/public ./public

# Copy repository-level files read by guard tests. These paths are outside the
# final Nginx runtime image because this is still the build stage.
COPY backend /app/backend
COPY docs /app/docs
COPY scripts /app/scripts
COPY .github /app/.github
COPY docker-compose*.yml /app/

RUN npm run test:ci && npm run typecheck && npm run build

FROM nginx:1.27-alpine AS runtime

COPY frontend/nginx.conf /etc/nginx/nginx.conf
COPY --from=build /app/frontend/dist /usr/share/nginx/html

RUN mkdir -p \
    /tmp/nginx/client_temp \
    /tmp/nginx/proxy_temp \
    /tmp/nginx/fastcgi_temp \
    /tmp/nginx/uwsgi_temp \
    /tmp/nginx/scgi_temp \
    && chown -R nginx:nginx /tmp/nginx /usr/share/nginx/html

USER nginx
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
  CMD wget -qO- http://127.0.0.1:8080/healthz >/dev/null || exit 1

CMD ["nginx", "-g", "daemon off;"]
