# Moodica web uygulaması (ASP.NET Core, .NET 10).
# Derleme:  docker build -t moodica-web .
# Yerelde uygulama + veritabanı:  docker compose --profile app up -d --build

# CI, Docker Hub'ın anonim çekme sınırına takılmamak için aynı resmî imajın aynasını verir (--build-arg NODE_IMAGE=...).
ARG NODE_IMAGE=node:24-alpine

# ---- Arayüz betikleri (TypeScript + Vite) — Node yalnızca bu aşamada, son imajda yok ----
FROM ${NODE_IMAGE} AS client
WORKDIR /source/src/Moodica.Web/ClientApp
COPY src/Moodica.Web/ClientApp/package.json src/Moodica.Web/ClientApp/package-lock.json ./
RUN npm ci --no-fund --no-audit
COPY src/Moodica.Web/ClientApp/ ./
# Çıktı: /source/src/Moodica.Web/wwwroot/dist
RUN npm run build

# ---- Derleme aşaması ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Önce yalnızca proje dosyası kopyalanır: paketler değişmedikçe restore katmanı önbellekten gelir.
COPY src/Moodica.Web/Moodica.Web.csproj src/Moodica.Web/
RUN dotnet restore src/Moodica.Web/Moodica.Web.csproj

COPY src/Moodica.Web/ src/Moodica.Web/
COPY --from=client /source/src/Moodica.Web/wwwroot/dist src/Moodica.Web/wwwroot/dist
# Betikler client aşamasında derlendi; SDK imajında Node yok.
RUN dotnet publish src/Moodica.Web/Moodica.Web.csproj --configuration Release --no-restore --output /app -p:SkipClientBuild=true
# Kaynak kitap (DECISION-51) yayın çıktısında yoksa imaj derlenmesin; yoksa sayfa ancak sunucuda hata verirdi.
RUN test -f /app/Resources/Kitap/tr/340.md && test -f /app/Resources/Kitap/en/340.txt && test -f /app/Resources/Kitap/aps-2024.pdf

# ---- Çalışma aşaması (yalnızca çalışma zamanı, SDK yok) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app .
# Yüklenen dosyalar için klasör; compose'da kalıcı birim bağlanır. Uygulama kullanıcısı yazabilmeli.
RUN mkdir -p /app/App_Data && chown $APP_UID /app/App_Data
# Uygulama root yerine imajın hazır, yetkisiz kullanıcısıyla çalışır.
USER $APP_UID
ENTRYPOINT ["dotnet", "Moodica.Web.dll"]
