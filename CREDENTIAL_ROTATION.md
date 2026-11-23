# Credential rotation

Rotate every credential in the AWS Secrets Manager secret (the one named by `AWS_SECRET_NAME`) **every 6 months**.

**Rotate now.** The credentials from the old `secrets.json` are in git history, so the first rotation is overdue. After that, rotate every 6 months from the date of the last rotation in the log below.

## What is rotated

| Key in the AWS secret | Used for |
|---|---|
| `DB_USERNAME`, `DB_PASSWORD` | PostgreSQL login (`fraud_db`) |
| `KAFKA_USER`, `KAFKA_PASSWORD` | Kafka SASL login |
| `API_USERNAME`, `API_PASSWORD` | Login to the fraud API |

The API password is checked against the `login` table, which stores PBKDF2 hashes. After changing it, update the row for that user (see `V1_0_8__login_attempts.sql` and `src/fraud_poc_project_ui/database`).

## Steps

1. **Create the new value** in each system first, so the old credential keeps working until the switch.
   - PostgreSQL: `ALTER ROLE <user> WITH PASSWORD '<new>';`
   - Kafka: create or update the SASL user and its ACLs on the broker.
   - API: update the password hash in the `login` table.
2. **Update the AWS secret** with a new JSON value. Keep the existing key names. Use the AWS console or:
   ```powershell
   aws secretsmanager put-secret-value --secret-id <AWS_SECRET_NAME> --region <AWS_REGION> --secret-string file://new-secret.json
   ```
   Delete `new-secret.json` afterwards.
3. **Redeploy** so the pods pick up the new values:
   ```powershell
   .\deploy-https.ps1
   ```
   If external secrets are enabled, check that the `ExternalSecret` shows `SecretSynced` before redeploying.
4. **Confirm** `/health/readiness` returns healthy, and that a login with the new API password succeeds.
5. **Remove the old credential** from the database and the broker.
6. **Record the rotation** below.

## Rotation log

| Date | Rotated by | Notes |
|---|---|---|
| | | |

## Rules

- Never commit a credential, including in `secrets.json`, `values*.yaml` or a deploy script. The local `secrets.json` is git-ignored.
- If a credential is exposed, rotate it immediately instead of waiting for the next date.
