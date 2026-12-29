# KKChat Production Deployment & Release Guide

## 1. Environment Variables (API Server)
Set these in `.env` next to `docker-compose.yml` (never commit `.env` to Git):
```env
KKCHAT_DB_CONN=Server=157.20.51.200;Initial Catalog=KKChat_DB;User ID=sa;Password=<SECRET>;MultipleActiveResultSets=True;Encrypt=false;TrustServerCertificate=true;Max Pool Size=1000;Min Pool Size=10;Pooling=true;Application Name=KKChat_API;
JWT_SIGNING_KEY=<MIN_32_CHAR_RANDOM_SECRET>
MSGCLUB_AUTH_KEY=<MSGCLUB_WHATSAPP_OTP_KEY>
MSGCLUB_SENDER_ID=<SENDER_ID>
PUBLIC_DOMAIN=chat.yourdomain.com
COTURN_SECRET=<RANDOM_HMAC_SECRET>
LIVEKIT_API_KEY=<LIVEKIT_KEY>
LIVEKIT_API_SECRET=<LIVEKIT_SECRET>
```

## 2. Start Self-Hosted Stack (Zero Firebase / Zero Google)
```bash
docker compose up -d --build
```
Services started:
- **KKChat API** (`.NET 11`, SignalR `ChatHub` + `CallHub`, HTTP `206` streaming, OpenAPI 3.2)
- **Redis** (SignalR scale-out & `HybridCache` L2)
- **Eclipse Mosquitto MQTT5** (`KKPush` persistent Android push)
- **Coturn** (STUN/TURN relay with HMAC creds & `Always Relay Calls` IP-hiding)
- **LiveKit SFU** (HD group audio/video calls)

Put Nginx / Caddy in front with Let's Encrypt TLS for HTTPS + WSS (`/hubs/chatHub`, `/hubs/callHub`, `/mqtt`, `/livekit`).

## 3. Android Release Keystore & AAB/APK Build
Generate a fresh release signing key (never reuse another app's keystore):
```bash
keytool -genkeypair -v -storetype PKCS12 -keystore android/app/kkchat-release.jks -alias kkchat -keyalg RSA -keysize 4096 -validity 10000
```
Set `RELEASE_STORE_FILE`, `RELEASE_STORE_PASSWORD`, `RELEASE_KEY_ALIAS`, `RELEASE_KEY_PASSWORD` in `android/gradle.properties` (git-ignored) and build:
```bash
cd android
./gradlew bundleRelease   # Play Store AAB
./gradlew assembleRelease # Direct APK
```

## 4. Database Schema Status (`157.20.51.200` → `KKChat_DB`)
- Migrations `001`–`009` applied (`SchemaMigrations` tracked)
- **36 Tables**, **73 Stored Procedures**, **4 Functions**, **4 TVPs** = **117 SQL Objects**
- Zero inline SQL in C# code (strict Dapper Stored Procedure architecture)
