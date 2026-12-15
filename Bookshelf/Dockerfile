# Build the application in an SDK stage so compilers stay out of the runtime image.
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS builder

WORKDIR /build

# Restore dependencies before copying source so code edits reuse cached layers.
COPY Bookshelf.csproj .
RUN dotnet restore

COPY . .
RUN dotnet publish -c Release -o /build/out --no-restore

# Run on a shell-less Ubuntu 24.04 chiseled runtime image as the non-root app user.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime

WORKDIR /app
COPY --from=builder /build/out .

USER 1654:1654
ENTRYPOINT ["dotnet", "Bookshelf.dll"]
