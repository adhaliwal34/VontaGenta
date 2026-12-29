# Builds the two images the deployment pipeline uses, from the repo root:
#
#   docker build --target web -t vontagenta-web .
#   docker build --target migrations -t vontagenta-migrations .
#
# The final images are "chiselled": they have no shell or package manager, and run
# as a user that isn't root. The digests fix the exact base images. Dependabot
# proposes updates to them.

# Must be a version that global.json allows
FROM mcr.microsoft.com/dotnet/sdk:10.0.405-noble@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /repo
COPY . .
RUN dotnet publish src/VontaGenta/VontaGenta.csproj -c Release -o /out/web \
 && dotnet publish src/VontaGenta.Migrations/VontaGenta.Migrations.csproj -c Release -o /out/migrations

# "extra" adds the culture data that the app needs to format dates and money
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra@sha256:d423e62cc92855b5bfcd0ddde7d03d11731d5e689ec82f7e93a1756302a400a8 AS web
WORKDIR /app
COPY --from=build /out/web .
EXPOSE 8080
ENTRYPOINT ["dotnet", "VontaGenta.dll"]

FROM mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled@sha256:4b36d20ce5c8478d4510d9c122decdbc449b9265784cf0c5d2f7955aefead3d0 AS migrations
WORKDIR /app
COPY --from=build /out/migrations .
ENTRYPOINT ["dotnet", "VontaGenta.Migrations.dll"]
