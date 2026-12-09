# Online deployment guide

MediVista needs one **server**, which runs the API and the PostgreSQL database. Every hospital PC runs **MediVista.exe** and connects to that server over HTTPS.

You need your own hosting account. Choose one of the options below.

| Option | Good for | Approx. cost per month* |
|---|---|---|
| A. Linux VPS + Docker (DigitalOcean, Hetzner, AWS Lightsail, Hostinger VPS, E2E Networks) | Most hospitals. Full control, lowest cost | ₹800 – ₹2,500 |
| B. Managed PaaS (Render, Azure App Service, Railway) plus a managed PostgreSQL service | No server administration | ₹1,500 – ₹6,000 |
| C. Server inside the hospital (Windows or Linux PC on the LAN) | No internet dependency inside the hospital | Hardware only |

\*Indicative only. Check the provider's current prices.

> **Data privacy:** patient data is sensitive health data. Prefer a data centre in India (Mumbai or Bangalore region). Keep backups, and limit who has server access.

---

## Settings (environment variables)

| Variable | Meaning |
|---|---|
| `ConnectionStrings__Default` | PostgreSQL connection, e.g. `Host=…;Port=5432;Database=medivista;Username=…;Password=…;SSL Mode=Require` |
| `Jwt__Key` | **Required.** A random secret of at least 32 characters. Generate one with `openssl rand -base64 48`. The API refuses to start with the placeholder value. |
| `Seed__AdminPassword` | Password for the first `admin` account (default `Admin@123`). It must be changed at first login. |
| `Seed__DemoData` | `true` only for a trial server. It adds sample doctors, services and demo users. |
| `Swagger__Enabled` | `true` shows the API explorer at `/swagger`. Keep it off on a live server. |
| `Proxy__TrustForwardedHeaders` | `true` when the API runs behind a load balancer or reverse proxy (always the case on PaaS and in the Docker stack). |
| `Hospital__TimeZone` | Default `Asia/Kolkata` |
| `Database__AutoMigrate` | Default `true`. The database tables are created and upgraded automatically at startup. |

---

## Option A — Linux VPS with Docker (recommended)

1. Create an Ubuntu 22.04 or 24.04 VPS with at least 2 GB RAM in the Mumbai or Bangalore region.
2. Point a domain at it: add a DNS **A record** such as `erp.yourhospital.com` → the server's IP address.
3. On the server:

   ```bash
   curl -fsSL https://get.docker.com | sh
   git clone <your repository URL> medivista && cd medivista
   cp .env.example .env
   nano .env            # set DOMAIN, DB_PASSWORD, JWT_KEY (and DEMO_DATA=true for a trial)
   docker compose up -d --build
   ```

4. After a minute, open `https://erp.yourhospital.com/health`. It should show `Healthy`. Caddy obtains the HTTPS certificate automatically.
5. On each hospital PC, start MediVista.exe, click **Server settings** and enter `https://erp.yourhospital.com`.

**What runs:**

- `db`: PostgreSQL 16, with its data in a Docker volume
- `api`: MediVista API
- `caddy`: HTTPS
- `backup`: a daily `pg_dump` into `./backups`, kept for 14 days

**Copy the backups off the server regularly**, for example to Google Drive or S3 with `rclone`.

**Update to a new version:**

```bash
git pull
docker compose up -d --build
```

Database changes are applied automatically.

**Restore a backup:**

```bash
docker compose exec -T db pg_restore -U medivista -d medivista --clean < backups/medivista-YYYYMMDD-HHMM.dump
```

**Firewall:** only ports 22, 80 and 443 should be open. PostgreSQL is not exposed to the internet.

---

## Option B — Managed PaaS

1. Create a managed PostgreSQL database, for example Render PostgreSQL, Azure Database for PostgreSQL, Neon or Supabase. Copy its host, user and password.
2. Create a web service from this repository using the **Dockerfile** in the repository root. The container listens on port **8080**.
3. Set the environment variables from the table above. At minimum:

   ```
   ConnectionStrings__Default = Host=<host>;Port=5432;Database=<db>;Username=<user>;Password=<pwd>;SSL Mode=Require
   Jwt__Key                   = <long random secret>
   Proxy__TrustForwardedHeaders = true
   ```

4. Use `/health` as the health-check path.
5. The service gets an HTTPS address such as `https://medivista-api.onrender.com`. Enter it in MediVista.exe under **Server settings**.

> Free tiers usually sleep when idle and may delete databases. Use a paid plan for real hospital use.

---

## Option C — Server inside the hospital

- **Windows server PC:**
  1. Install PostgreSQL 16 from postgresql.org.
  2. Publish the API with `dotnet publish src/MediVista.Api -c Release -r win-x64 --self-contained -o C:\MediVista\Api`.
  3. Set the environment variables, then run `MediVista.Api.exe`. You can install it as a Windows service with `sc create`, or use NSSM.
  4. Open port 5080 in Windows Firewall for the LAN only.
- **Linux server PC:** use Option A on the LAN. For an internal-only name, replace the Caddyfile site address with `:80`.
- **Desktop PCs:** set the server to `http://<server-PC-IP>:5080` (LAN) or the HTTPS address.

For access from outside the hospital, use a VPN or a domain with HTTPS. Never expose plain HTTP to the internet.

---

## Pre-set the server for every PC

Put a text file named `server.txt` next to `MediVista.exe`, containing one line, the server address:

```
https://erp.yourhospital.com
```

Then copy the folder to every PC. Staff will not need to type the address.

## After going live — checklist

- [ ] The `admin` password has been changed, and each staff member has their own login
- [ ] `Seed__DemoData` is `false`, or the demo users have been deactivated in **Users**
- [ ] Hospital name, address, GSTIN and phone are set (Masters → Hospital details). They appear on every print
- [ ] Departments, doctors, schedules, services and rates match your hospital
- [ ] Backups run, and one restore has been tested
- [ ] A printer is configured for tokens (80 mm) and bills (A4)
