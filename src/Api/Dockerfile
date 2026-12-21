# syntax=docker/dockerfile:1
# Контекст сборки — корень репозитория: docker build -f src/Api/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Сначала только csproj: слой restore кэшируется, пока не меняются зависимости.
COPY CompanyDocs.slnx ./
COPY src/Domain/CompanyDocs.Domain.csproj src/Domain/
COPY src/Application/CompanyDocs.Application.csproj src/Application/
COPY src/Infrastructure/CompanyDocs.Infrastructure.csproj src/Infrastructure/
COPY src/Api/CompanyDocs.Api.csproj src/Api/
RUN dotnet restore src/Api/CompanyDocs.Api.csproj

COPY src/ src/
RUN dotnet publish src/Api/CompanyDocs.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
# Каталог файлового хранилища (отдельный volume), доступный непривилегированному пользователю.
RUN mkdir -p /data/storage && chown -R app:app /data
COPY --from=build /app/publish .
USER app
ENV ASPNETCORE_URLS=http://+:8080 \
    FileStorage__RootPath=/data/storage
EXPOSE 8080
ENTRYPOINT ["dotnet", "CompanyDocs.Api.dll"]
