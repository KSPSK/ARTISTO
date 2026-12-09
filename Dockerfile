# Build the React frontend separately so Node.js is not needed at runtime.
FROM node:22-bookworm-slim AS frontend
WORKDIR /src/ClientApp
COPY ClientApp/package.json ClientApp/package-lock.json ./
RUN npm ci
COPY ClientApp/ ./
RUN npm run build

# Publish the API; the frontend has already been built in the previous stage.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY ARTISTO.csproj ./
RUN dotnet restore ARTISTO.csproj
COPY . ./
RUN dotnet publish ARTISTO.csproj -c Release -o /app/publish --no-restore -p:SkipFrontendBuild=true -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=backend /app/publish ./
COPY --from=frontend /src/ClientApp/build/ ./wwwroot/
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 10000
USER $APP_UID
# Render supplies PORT; 10000 also works when running the container locally.
ENTRYPOINT ["sh", "-c", "exec dotnet ARTISTO.dll --urls http://0.0.0.0:${PORT:-10000}"]
