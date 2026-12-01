FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY NoteHub.slnx ./
COPY NoteHub.Core/NoteHub.Core.csproj NoteHub.Core/
COPY NoteHub.Infrastructure/NoteHub.Infrastructure.csproj NoteHub.Infrastructure/
COPY NoteHub.Tests/NoteHub.Tests.csproj NoteHub.Tests/
COPY NoteHub.Web/NoteHub.Web.csproj NoteHub.Web/

RUN dotnet restore NoteHub.slnx

COPY . .
RUN dotnet test NoteHub.slnx -c Release --no-restore
RUN dotnet publish NoteHub.Web/NoteHub.Web.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
CMD ["sh", "-c", "dotnet NoteHub.Web.dll --urls http://0.0.0.0:${PORT:-80}"]
