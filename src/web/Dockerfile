FROM node:22-alpine AS build
WORKDIR /app
ARG VITE_API_URL
ARG VITE_SSO_ENABLED=false
ENV VITE_API_URL=$VITE_API_URL
ENV VITE_SSO_ENABLED=$VITE_SSO_ENABLED
COPY package*.json ./
RUN npm install
COPY . .
RUN npm run build

FROM nginx:stable-alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
HEALTHCHECK --interval=10s --timeout=3s --retries=10 CMD wget -q -O - http://127.0.0.1/ || exit 1
