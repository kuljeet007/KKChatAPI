# KKChatAPI

Production **.NET 11 (`net11.0`, C# 15)** backend for **KKChat** — a private, WhatsApp-surpassing chatting & calling app with **zero Firebase/FCM**.

## Highlights
- **SQL Server (`KKChat_DB` on `157.20.51.200`):** 117 objects (**36 Tables**, **73 Stored Procedures**, **4 Functions**, **4 TVPs**) — zero inline SQL.
- **Auth:** Dual Phone/Email OTP (Kirayago MsgClub WhatsApp API) + Password, signed JWT + rotating Refresh Tokens (with reuse detection), Linked Devices.
- **Real-Time:** SignalR 11 (`ChatHub` + `CallHub`) with MessagePack, multi-device `PresenceService`, non-blocking `Channels` queue, scheduled message `READPAST` dispatcher.
- **Media:** Free MIT **`SkiaSharp 4.153.1` + `Blurhash.Core 4.2.1`** (EXIF strip + thumbnails + BlurHash), chunked 2GB uploads, HTTP `206` range streaming, SSRF-safe link previews, atomic View-Once.
- **Security:** `NSec.Cryptography` Ed25519 **Sealed Sender** certs, **PQXDH** (`X25519 + ML-KEM/Kyber`) prekey bundle infrastructure.
- **Calling:** WebRTC P2P + Coturn HMAC TURN (`forceRelay` IP-hiding) + **LiveKit SFU** group calls.
- **Push:** 100% FCM-free **`KKPush`** (`MQTTnet 5.2` + `UnifiedPush/ntfy` + direct `dotAPNS 4.6`).
- **API Docs:** Native OpenAPI 3.2 + **Scalar Moon UI** (`/scalar/v1`).

## Run Locally
Configure secrets with `dotnet user-secrets` (`ConnectionStrings:KKChatDb`, `WhatsAppOtp:AuthKey`, `WhatsAppOtp:SenderId`), then:
```bash
dotnet test KKChat_API.sln -c Release
dotnet run --project KKChat_API/KKChat_API.csproj
```
See [DEPLOYMENT.md](DEPLOYMENT.md) for the Docker Compose production stack.
