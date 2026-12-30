# Fraud Detection PoC – Solution Overview

This document explains the C# solution that implements the brief:

> Create a system that processes categorized transaction events and flags potential fraud. Apply a set of fraud rules per transaction based on different criteria and then store them in a data store. Allow the retrieval of this data via an API.

It is written from the code as it stands. Where something was not verified by running it, that is stated.

---

## 1. At a glance

| Brief requirement | How the solution meets it |
|---|---|
| Process categorized transaction events | Consumes JSON `TransactionEvent` messages from a Kafka topic, in batches, using a background worker per partition. Events are validated before scoring. |
| Apply fraud rules per transaction | Five configurable `IFraudRule` implementations are evaluated against every transaction. Each rule contributes a weighted score. |
| Flag potential fraud | A transaction is flagged when the capped, summed score reaches `FlagThreshold` (default 40). The triggered rule codes are stored as the reason. |
| Store the results | PostgreSQL. Each transaction is written to `fraud_event`, with one row per rule in `fraud_rule_result`, inside one DB transaction. |
| Retrieve via an API | ASP.NET Core REST API under `api/fraud`, JWT-protected, with filtering and paging. |

Technology: .NET 10 (`net10.0`), ASP.NET Core, Confluent.Kafka 2.16.0, Npgsql 10.0.3 (raw SQL and stored procedures), Polly resilience pipelines, Serilog, Swashbuckle (Swagger), xUnit.

---

## 2. Solution structure

The solution is four projects plus three test projects.

| Project | Role | Key contents |
|---|---|---|
| `fraud_poc_project_buss` | Business logic and shared models. | Fraud rules (`FraudRules.cs`), scoring (`Service/FraudEvaluationService.cs`), event validation (`Helper/TransactionEventValidator.cs`), DTOs (`Dto/`), settings classes (`Models/Settings/`). |
| `fraud_poc_project_repo` | Data access and Kafka producer. | `FraudRepository.cs` (Npgsql calls to stored procedures and functions), `Kafka/FraudProducer.cs` (produces to topics, including the dead-letter topic), `Connection/DBConnection.cs`. |
| `fraud_poc_project_ui` | Host: the ASP.NET Core API, the Kafka consumer, auth, metrics, health checks, DB migration scripts. | `Program.cs`, `Controllers/`, `Kafka/Consumer/`, `Services/`, `Middleware/`, `database/` (versioned SQL scripts). |
| `fraud_poc_project_buss` dependencies | — | Referenced by both `repo` and `ui`. |
| `tests/fraud_poc_project_buss.Tests` | Unit tests for rules, scoring, validation. | One test class per rule. |
| `tests/fraud_poc_project_repo.Tests` | Repository tests. | `FraudRepositoryTests.cs` (contract), `FraudRepositoryConstructorTests.cs`, `FraudRepositoryIntegrationTests.cs` (needs PostgreSQL). |
| `tests/fraud_poc_project.Tests` | API, controller, metrics, integration, load and stress tests. | `Integration/`, `LoadTests/`, `StressTests/`. |

Dependency direction: `ui` → `repo` → `buss`. `buss` depends on nothing in the solution, so the rules can be unit-tested without Kafka or a database.

---

## 3. End-to-end flow

```mermaid
flowchart LR
    P[Upstream producer] -->|JSON TransactionEvent| K[(Kafka transaction topic)]
    K --> W[FraudConsumerWorker<br/>one per partition]
    W --> V{Deserialise +<br/>validate}
    V -- invalid / malformed --> DT[(dlt_kafka table)]
    V -- valid, batch of up to 5 --> E[FraudEvaluationService<br/>run 5 rules, score, flag]
    E --> S[(PostgreSQL<br/>fraud_event + fraud_rule_result)]
    E -- evaluation failure --> KD[(Kafka DLT topic)]
    S --> API[FraudController<br/>GET api/fraud/events...]
    API --> A[Analyst client]
```

Step by step:

1. **Ingest.** `FraudConsumer` (a `BackgroundService`) starts one `FraudConsumerWorker` per partition of the transaction topic. The partition count is read from `KafkaAdminOptions:TopicOptions`. Each worker uses a Kafka consumer group with `EnableAutoCommit = false`.
2. **Batch.** Messages accumulate until one of three triggers fires: batch size reached (`BatchSize`, 5 in the RELEASE/Test config), batch timeout (`BatchProcessTimeout`, 5 s), or partition EOF.
3. **Deserialise and validate.** Each message is parsed with Newtonsoft. `TransactionEventValidator` then checks it (section 5.1). Bad messages are written to the `dlt_kafka` table and skipped. They are never scored or persisted.
4. **Evaluate.** `FraudEvaluationService.Evaluate` runs every registered `IFraudRule` and computes the score and flag (section 4).
5. **Persist.** `FraudRepository.SaveFraudEvaluationAsync` calls `sp_insert_fraud_event`, then `sp_insert_fraud_rule_result` once per rule, in a single database transaction. The write is wrapped in a Polly retry pipeline (`"exception"`).
6. **Commit.** After the batch is handled, offsets are committed manually for each partition in the batch (last processed offset + 1). Dead-lettered messages count as processed.
7. **Failure handling.**
   - Evaluation failure (`FraudEvaluationException`) → sent to the Kafka dead-letter topic (`TransactionTopicDtl`, `poc-fraud-dev-dtl` in config), falling back to `dlt_kafka` if that also fails.
   - Database failure → recorded in `dlt_kafka`.
   - Any other error → the worker fails, and `FraudConsumer` restarts it up to `StartWorkerRetry` times (2 in config) from the last committed offset.
8. **Query.** Analysts query the stored results through the REST API (section 6).

---

## 4. Fraud rules and scoring

### 4.1 The five rules

All rules implement `IFraudRule` (`RuleCode`, `RuleDescription`, `Evaluate(TransactionEvent)`) and read their own settings block from the `FraudRules` configuration section. Each rule has an `Enabled` switch. A disabled rule still produces a result row, with `IsTriggered = false`, `ScoreContribution = 0` and the description "Rule disabled", so every stored event has one result per rule.

| Rule code | What it detects | Trigger condition | Default settings | Default score |
|---|---|---|---|---|
| `HIGH_AMOUNT` | Unusually large transaction | `abs(Amount) > Threshold` | Threshold 50 000 | 40 |
| `FOREIGN_CNP` | Card-not-present purchase from abroad | (`TransactionType` = `CNP` or `Channel` = `Online`) AND `CountryCode` is set and differs from `HomeCountry` | HomeCountry `ZA` | 35 |
| `ATM_WITHDRAWAL_LIMIT` | ATM cash withdrawal above the single-transaction limit | (`TransactionType` = `ATM` or `Channel` = `ATM`) AND `abs(Amount) > Limit` | Limit 5 000 | 30 |
| `ROUND_AMOUNT` | Large round-number amount, a common fraud pattern | `abs(Amount) >= MinimumAmount` AND `abs(Amount) % RoundnessMultiple == 0` | Minimum 1 000, multiple 1 000 | 10 |
| `HIGH_RISK_MERCHANT` | Purchase in a high-risk merchant category | `MerchantCategory` is in the configured list (case-insensitive) | `gambling, casino, crypto, cryptocurrency, money_transfer, wire_transfer` | 25 |

Notes on the rules:
- Amount comparisons use `Math.Abs`, so reversals and negative amounts are treated the same as debits.
- Category and country matching is case-insensitive. An event with a missing `CountryCode` or `MerchantCategory` is rejected by the validator (section 5.1), so the rules never see it. The rules also skip a blank value, as a safeguard.
- `HighRiskCategories` is a comma-separated string, parsed into a case-insensitive set.

### 4.2 Scoring and flagging (`FraudEvaluationService`)

1. Every rule is evaluated, triggered or not.
2. `FraudScore` = sum of `ScoreContribution` for triggered rules, capped at `MaxScore` (100).
3. `IsFlagged` = `FraudScore >= FlagThreshold` (40).
4. `FlaggedReason` = comma-separated codes of the triggered rules, only when flagged.

What this means in practice with default settings:

| Combination | Score | Flagged? |
|---|---|---|
| `HIGH_AMOUNT` alone | 40 | Yes |
| `FOREIGN_CNP` alone, or `ATM_WITHDRAWAL_LIMIT` alone | 35 / 30 | No |
| `FOREIGN_CNP` + `ROUND_AMOUNT` | 45 | Yes |
| `FOREIGN_CNP` + `ATM_WITHDRAWAL_LIMIT` | 65 | Yes |
| `HIGH_RISK_MERCHANT` + `ROUND_AMOUNT` | 35 | No |
| All five rules | 140, capped to 100 | Yes |

The sum of the default contributions is 140, so the 100 cap takes effect when most rules fire together.

All weights, the threshold, the cap and the rule settings live in `appsettings*.json` under `FraudRules`. Changing a rule does not need a code change, but adding a new rule does (a new class implementing `IFraudRule`, registered in DI).

---

## 5. Data handling

### 5.1 Validation (`TransactionEventValidator`)

Runs before scoring. Every failure is collected and the event is dead-lettered with the full list of errors.

- `TransactionId` must not be empty.
- `CustomerId` and `AccountId` are required, max 100 characters.
- `CountryCode` and `MerchantCategory` are required (blank is rejected). Without them the foreign-country and high-risk-category rules could not be applied, so the event is dead-lettered instead of scored.
- `Amount` must be non-zero and within ±1 trillion (fits `NUMERIC(18,2)` with headroom).
- `Currency` must be a 3-letter uppercase ISO code.
- `TransactionType` is required and must be one of `POS`, `ATM`, `EFT`, `CNP`.
- Length limits: `Channel` 50, `CountryCode` 10, `MerchantCategory` 100, `MerchantName` 250.
- `TransactionTime` is required and must not be more than 5 minutes in the future (clock-skew tolerance).
- Timestamps with no offset are treated as UTC before persisting. Npgsql rejects unspecified-kind values for `timestamptz`.

### 5.2 Database schema

Managed by versioned SQL scripts in `fraud_poc_project_ui/database/`. They run on every startup and are written to be re-runnable. The schema name comes from `Database:DBSchema` (default `fr`).

| Object | Purpose |
|---|---|
| `fraud_event` | One row per transaction: the event fields as consumed, plus `is_flagged`, `fraud_score` (NUMERIC(5,2)) and `flagged_reason`. `transaction_id` is unique. Indexed on `customer_id`, `transaction_time` and `is_flagged`. |
| `fraud_rule_result` | One row per (event, rule): `rule_code`, `rule_description`, `is_triggered`, `score_contribution`. Foreign key to `fraud_event` with cascade delete. Unique on (`fraud_event_id`, `rule_code`). |
| `dlt_kafka` | Dead-letter table for messages that could not be processed: raw payload, topic, error text (max 2 000 characters), timestamp. |
| `sp_insert_fraud_event` | Upsert on `transaction_id`. A redelivered event updates the evaluation fields rather than failing. Returns the new `id`. |
| `sp_insert_fraud_rule_result` | Upsert on (`fraud_event_id`, `rule_code`). |
| `sp_insert_dlt_error` | Writes to `dlt_kafka`. |
| `fn_select_fraud_events` | Filtered, paged query used by the events endpoint. |
| `fn_select_fraud_rule_results` | Rule results for one event. |

Idempotency: Kafka delivery is at-least-once, so the same transaction can arrive twice. The `transaction_id` upsert and the (event, rule) upsert make a redelivery overwrite the same rows instead of duplicating them. V1_0_7 also removes duplicates left by earlier versions before adding the unique constraint.

---

## 6. The API

Base path `api/fraud`. Swagger is served at `/swagger`. Outside the `loc` environment, Swagger UI only offers GET, POST and PUT as submit methods. The app listens on port 8083 outside `loc`.

| Method | Route | Auth | Purpose |
|---|---|---|---|
| POST | `/api/fraud/login` | Anonymous | Exchanges a username and password for a JWT (Bearer, default 60 minutes). Five failures lock the account for 15 minutes. Locked attempts return 429. |
| GET | `/api/fraud/events` | `AnalystOrAdmin` policy (Analyst or Admin role) | Lists stored fraud evaluations, with optional filters and paging. |
| GET | `/api/fraud/events/{fraudEventId}/rules` | `AnalystOrAdmin` policy | Returns the per-rule results for one event. Returns 404 if the event does not exist. |

Login credentials are not stored in a database. `API_USERNAME` holds comma-separated `policy:username` entries, for example `1:fraud-analyst,2:fraud-admin,3:fraud-analyst-or-admin`. `API_PASSWORD` holds one password per entry, in the same position. The number before the colon is an `AppPolicies` value: 1 = Analyst, 2 = Admin, 3 = AnalystOrAdmin. The token role comes from that policy: Analyst gives `Analyst`, Admin gives `Admin`, and AnalystOrAdmin gives `Analyst`. So an AnalystOrAdmin login cannot call Admin-only endpoints. Passwords are compared in constant time against every entry. The app fails at startup if the two lists differ in length or an entry is malformed.

Filters on `GET /api/fraud/events` (all optional):

| Parameter | Type | Notes |
|---|---|---|
| `DateFrom`, `DateTo` | string | Format `yyyy-MM-dd HH:mm:ss`. Validated by regex. |
| `CustomerId` | string | Exact match. |
| `IsFlaggedOnly` | bool | `true` returns flagged events only. |
| `TransactionType` | string | e.g. `POS`, `ATM`, `EFT`, `CNP`. |
| `MinFraudScore` | decimal | Score at or above this value. |
| `Page` | int | 1-based, default 1. |
| `PageSize` | int | Default 50, max 500. |

Response shape: a list of `FraudEventRecord`, each with the transaction fields (`Event`), `IsFlagged`, `FraudScore`, `FlaggedReason` and `RuleResults`. Each rule result has `RuleCode`, `RuleDescription`, `IsTriggered` and `ScoreContribution`.

Other endpoints in the same host:
- `api/metrics/*` (AnalystOrAdmin policy): snapshot, summary, transactions, performance, per-rule stats, authentication, database, Kafka. `POST api/metrics/reset` clears them.
- `api/load/simulate` (Admin policy): runs a load simulation. The controller is compiled only in Debug builds, so the endpoint does not exist in Release.
- Health checks (`ConfigureHealthChecks`), including a Kafka broker check and Kubernetes probes.

Cross-cutting concerns:
- **Correlation IDs** (`CorrelationIdMiddleware`, registered in `Program.cs`): reads or generates an `X-Correlation-ID` per HTTP request, echoes it in the response and adds it to the log scope. It applies to API requests only. Kafka processing uses the `CorrelationId` carried in the event payload instead.
- **XSS validation** (`CheckForXssMiddleware` and `[ValidateXss]` on controllers).
- **CORS** configured from `CorsSettings`.
- **Forwarded headers** are only trusted from configured `KnownProxies` (Traefik).
- **Secrets:** the application reads `API_USERNAME`, `API_PASSWORD`, the database and Kafka credentials from configuration (environment variables). The application never calls a cloud secret service. In Kubernetes, the values come from the Kubernetes secret `fraud-poc-api-secrets`, which is created from a SealedSecret (see the Secrets in Kubernetes bullet in section 10). Locally, when the environment is `loc`, `secrets.json` is loaded instead (git-ignored).

---

## 7. Configuration reference

| Section | Key settings (defaults from `appsettings.json`) |
|---|---|
| `FraudRules` | Per-rule thresholds, scores and `Enabled`; `FlagThreshold` 40; `MaxScore` 100. |
| `KafkaSettings` | Broker settings, topic and partition definitions (`TopicOptions`), `ConsumerSettings` (`TransactionTopic`, `BatchSize` 5, `BatchProcessTimeout` 5 s, `ConsumeMessageIntervalMs` 10, `StartWorkerRetry` 2), producer and idempotence settings. |
| `ConnectionStrings:PostgreSQL` | Database connection. |
| `API_USERNAME`, `API_PASSWORD` (environment or `secrets.json`) | API logins in `policy:username` form. See section 6. |
| `Database:DBSchema` | Schema name, default `fr`. |
| `LoginSecuritySettings` | Max failed attempts 5, failure window 15 min, lockout 15 min, rate limit 10 per minute. |
| `ForwardedHeaders:KnownProxies` | Trusted proxy IPs. |

Environment-specific files exist for `RELEASE`, `Test`, `LOC`. All of them use the fraud rule values above. `LOC`, `Test` and `RELEASE` set the login failure window and lockout to 1 minute. The `ResiliencePipeLineSettings` section configures the Polly retry pipeline (`"exception"`) used around database writes and dead-letter production.

---

## 8. Observability

- **Logging:** Serilog to console and file. Sensitive payloads are logged through a dedicated `LogSensitiveData` helper. Repository errors log identifiers only (`CorrelationId`, `TransactionId`), not customer or amount data.
- **Metrics:** `MetricsService` (singleton) tracks per-rule trigger counts and timings, transaction counts and flagged counts, database and Kafka operation timings, and authentication attempts. These counters are held in memory, so each instance has its own. They are exposed through the `api/metrics` endpoints.
- **Health:** ASP.NET Core health checks, plus a Kafka broker check.

---

## 9. Testing

| Project | What it covers | Notes |
|---|---|---|
| `fraud_poc_project_buss.Tests` | Each rule's trigger and non-trigger cases, disabled-rule behaviour, scoring and cap, flag threshold, validator rules. | Pure unit tests, no infrastructure. |
| `fraud_poc_project_repo.Tests` | Repository contract tests (mocked interface), constructor configuration checks, and integration tests for `FraudRepository` against a live PostgreSQL database: saving events and rule results, filtering, paging, rollback on failure, and the dead-letter table. | Integration tests need PostgreSQL (see 9.1). |
| `fraud_poc_project.Tests` | Controller tests, API tests through a test fixture, business integration tests, metrics tests, login-attempt tracker tests, authentication tests (credential parsing and policy-to-role mapping), role-access API tests (each login's token, and endpoint access for Analyst, Admin and AnalystOrAdmin), plus load and stress test classes.

There are 267 `[Fact]`/`[Theory]` attributes across the test projects (247 facts and 20 theories). A theory runs once for each data row, so the number of test cases in a run is higher than the attribute count. Take the case count from the latest test run, not from this document.

### 9.1 Test dependencies and when tests fail

| Project | Needs running | Fails when |
|---|---|---|
| `fraud_poc_project_buss.Tests` | Nothing. Pure unit tests. | A rule's logic, threshold, score or cap changes, or the validator rules change. |
| `fraud_poc_project_repo.Tests` (contract and constructor tests) | Nothing. | The repository constructor stops reading `ConnectionStrings:PostgreSQL` or `Database:DBSchema`. |
| `fraud_poc_project_repo.Tests` (`FraudRepositoryIntegrationTests`) | PostgreSQL on `localhost:5432`, database `fraud_db`, with the `fr` schema migrated (the API creates it on first start). Connection string is `postgres`/`postgres` by default, or set the `FRAUD_TEST_PG` environment variable. | PostgreSQL is not running or is unreachable, the `fr` schema is missing, or a stored procedure or function signature changes without the repository code being updated. |
| `fraud_poc_project.Tests` | PostgreSQL on `localhost:5432` (as above) and Kafka on `localhost:9094` using SASL_PLAINTEXT with the test user from `ApiTestFixture`. Start the docker-compose stack first. | Kafka is not running (the fixture fails with `Broker transport failure`), the broker rejects the test credentials, PostgreSQL is unreachable, or an API route, role or response shape changes. |

The test credentials in `ApiTestFixture` and `FraudRepositoryIntegrationTests` are local test values only. They are not the production secrets.

Coverage is collected with Coverlet using `src/tests/coverlet.runsettings`. The following are excluded from coverage: Migrations, `Program`, `Startup`, DTOs, `Helper` classes, `DBConnection` (it needs a live database in its constructor), and `FraudProducer` (it needs a live Kafka broker). `FraudRepository` is measured, through the integration tests. Coverage figures change between runs, so take them from the latest report, not from this document.

---

## 10. Deployment

- **Local:** `scripts/docker-compose.traefik.postgresql.yml` brings up Traefik and PostgreSQL. Run the `fraud_poc_project` project with the `loc` environment.
- **Container:** `Dockerfile` builds the image. `scripts/deploy-https.ps1` builds it on the PC with a version tag (`<yyyyMMdd-HHmmss>-<git short SHA>`), then installs it into a local Kubernetes cluster (Rancher Desktop) over HTTPS. Add `-Push` to also push that tag to Docker Hub (needs `docker login` first).
- **CI (`docker-publish.yml`):** on pull requests to `main`, the workflow builds the image, lints the Helm chart and renders it for `dev`, uploads the rendered manifest as a workflow artifact, then comments on the PR with the result of each check. On pushes to `main` and `K8S`, it lints and renders the chart and uploads the rendered manifest as an artifact. The `publish-image` job runs on those pushes and on manual runs, and it builds the image and pushes it to Docker Hub as `therrons982/fraud-poc-api` with the commit SHA and `latest` tags. The job uses the `DOCKERHUB_USERNAME` and `DOCKERHUB_TOKEN` repository secrets. It does not run on pull requests.
- **Helm chart:** `charts/` is the Kubernetes deployment, installed by `deploy-https.ps1` and linted by the CI workflow. It has no AWS dependency.
- **Secrets in Kubernetes:** the Sealed Secrets controller (installed in `kube-system` by `scripts/up-local.ps1`) decrypts a SealedSecret into the Kubernetes secret `fraud-poc-api-secrets`. `scripts/create-sealed-secrets.ps1` prompts for the six credentials, generates `JWT_SECRET`, seals the secret for the local cluster, and saves the result to `deploy/local/sealed-secret.yaml` (git-ignored). The chart reads the secret with `secretKeyRef` and never creates it. A sealed file only works on the cluster it was sealed for, so each machine creates its own.
- **Container hardening:** the chart sets `readOnlyRootFilesystem`. `/tmp` is an emptyDir volume.
- **Credential rotation:** credentials are rotated by re-running `scripts/create-sealed-secrets.ps1` and then `scripts/deploy-https.ps1`. Database credentials are handled by the DBA.
- **Database SSL:** the application sets `SSLMode=Disable` for the `LOC` and Rancher environments and `SSLMode=Require` for all others. When a database is set up for Production or Staging, its connections must show `ssl = true`. Check with `SELECT a.datname, s.ssl, s.version FROM pg_stat_ssl s JOIN pg_stat_activity a ON a.pid = s.pid WHERE a.datname IS NOT NULL;` while the application is connected. `ssl = false` on Production or Staging means the connection is not encrypted and must be fixed before go-live. The local database (shared with the Rancher instance) is expected to show `ssl = false`.

### 10.1 Runtime stack and internet requirement

**The solution requires an internet connection.** The NuGet packages are restored from `src/nuget-packages` (offline), but the container images, the Helm chart and the `kubeseal` tool are downloaded when they are first used. Each PC that runs the local or Kubernetes setup needs access to the sources below, or to a pre-loaded copy of them.

| Component | Version or source | Used by | Downloaded from |
|---|---|---|---|
| Docker Desktop or Rancher Desktop | Installed on the PC | Runs the Compose stack and the Kubernetes cluster | Vendor installer |
| Kubernetes (Rancher Desktop context `rancher-desktop`) | Installed on the PC | Hosts the API (`fraud-poc-api` namespace) | Rancher Desktop |
| `kubectl`, `helm` | Bundled with Rancher Desktop | Deployment and secret scripts | Rancher Desktop |
| `kubeseal` | Latest release, manual download | `scripts/create-sealed-secrets.ps1` seals the application secret | GitHub releases (bitnami-labs/sealed-secrets) |
| Sealed Secrets controller | Chart from Bitnami, latest (not pinned) | Decrypts the sealed secret in the cluster (`kube-system`) | Bitnami OCI registry (`registry-1.docker.io/bitnamicharts`) and Docker Hub |
| PostgreSQL | `postgres:16-alpine` | Fraud data store | Docker Hub |
| Kafka | `bitnamilegacy/kafka:3.9.0` | Transaction event stream | Docker Hub |
| Kafka UI | `provectuslabs/kafka-ui:latest` | Kafka administration in the browser | Docker Hub |
| Traefik | `traefik:v3.6` (main Compose file) | Reverse proxy and HTTPS entry point | Docker Hub |
| Fraud API image | `therrons982/fraud-poc-api:<version>` (built by `deploy-https.ps1`, or the commit SHA from CI). The chart default is still `latest`, which the deploy script overrides. | The application | Docker Hub (pushed by the `publish-image` job or `deploy-https.ps1 -Push`). The cluster uses the image on the PC with `pullPolicy: IfNotPresent`. |
| .NET SDK | .NET 10 | Build and test | Microsoft (installed on the PC) |
| NuGet packages | `src/nuget-packages` | Build and test | Offline, bundled with the repository |

Every PC that sets up the solution needs the internet for the first run. Later runs also need it, because Docker pulls any base image not already on the PC. The Fraud API image is built on the PC by `deploy-https.ps1`, so it is not pulled from Docker Hub for a local deployment.

### 10.2 Deployment flow and workflow actions

Two paths exist and they do not call each other. The local path is started by hand with `scripts/deploy-https.ps1`. 
The CI path is started by GitHub when code is pushed or a pull request is opened. The CI path never deploys to the cluster.

```mermaid
flowchart TD
    HUB[("Docker Hub: therrons982/fraud-poc-api")]

    subgraph LOCAL["Local deployment (run by hand on the PC)"]
        SS["scripts/create-sealed-secrets.ps1<br/>(once per cluster)"] -->|writes| SF["deploy/local/sealed-secret.yaml"]
        CERT["certs/localhost.crt and localhost.key"] -->|read by| DEP
        SF -->|read by| DEP
        DEP["scripts/deploy-https.ps1"] -->|"1. docker build"| DF["Dockerfile"]
        DF --> IMG["Local image with generated tag"]
        DEP -->|"2. helm upgrade --install"| CH["charts/ with values-localhost-https.yaml"]
        CH --> K8S["Kubernetes namespace fraud-poc-api"]
        DEP -->|"3. kubectl apply secret, create TLS secret, rollout restart"| K8S
        DEP -.->|"only with -Push: docker push"| HUB
    end

    subgraph CI[".github/workflows/docker-publish.yml"]
        PRE["Pull request to main"] --> JPR["job ci-pr"]
        PSH["Push to main or K8S"] --> JMAIN["job ci-main"]
        PSH --> JPUB["job publish-image"]
        MAN["Manual run"] --> JPUB
        JPR -->|"docker build, helm lint, helm template values-dev.yaml"| CMT["Comment on the PR with each step's result"]
        JPR -->|"upload rendered.yaml"| ART1["Artifact rendered-dev-pr-NUMBER"]
        JMAIN -->|"helm lint, helm template values-dev.yaml"| ART2["Artifact rendered-dev-SHA"]
        JPUB -->|"Dockerfile: build and push"| HUB
    end
```

**Actions per GitHub job** (the current `docker-publish.yml`, commit `60afe67b`, which is not yet pushed to GitHub):

| Job | Runs when | Actions, in order | Result |
|---|---|---|---|
| `ci-pr` | A pull request targets `main` | 1. Checkout the repository. 2. Docker image builds: `docker build` the `Dockerfile` with `APP_PORT=8080` and tag `fraud-poc-api:ci`, not pushed. 3. Install Helm. 4. Helm lint passed: `helm lint charts`. 5. Helm template rendered for dev: `helm template` with `values-dev.yaml` into `rendered.yaml`. 6. Upload `rendered.yaml` as artifact `rendered-dev-pr-<PR number>` (14 days), only if step 5 succeeded. 7. Comment on the PR with a tick or cross for each of steps 2, 4 and 5. The comment runs even when a check fails, so the failed check is shown. | Comment on the PR and a rendered artifact. Nothing is pushed. |
| `ci-main` | A push to `main` or `K8S` (its `if` is `github.event_name == 'push'`, so manual runs skip it) | 1. Checkout. 2. Install Helm. 3. `helm lint charts`. 4. `helm template` with `values-dev.yaml` into `rendered-dev.yaml`. 5. Upload `rendered-dev.yaml` as artifact `rendered-dev-<commit SHA>` (14 days). | Rendered artifact. No image is built. |
| `publish-image` | A push to `main`, `K8S`, or a manual run | 1. Checkout. 2. Log in to Docker Hub with `DOCKERHUB_USERNAME` and `DOCKERHUB_TOKEN`. 3. Build the `Dockerfile` and push `therrons982/fraud-poc-api:<commit SHA>` and `:latest`. | Two tags pushed to Docker Hub on every push. |

Points to know from this flow:

- `publish-image` has no `needs:` on `ci-main`, so the image is pushed even when the Helm lint fails. The two jobs run in parallel.
- Every push to `main` or `K8S` also moves `:latest` on Docker Hub. The local deployment does not use `:latest`.
- The PR comment lists only the three checks the job runs: "Docker image builds", "Helm lint passed" and "Helm template rendered for dev". Each line shows the outcome of its step (tick, cross, or skipped), so a failed check is visible on the PR. The comment does not say that the app started, because the job does not start it.
- `deploy-https.ps1` reads the image built on the PC. It never reads the image tag from CI, and CI never runs the deploy script.
- The rendered manifests are uploaded as workflow artifacts (kept 14 days), so a reviewer can download the Kubernetes objects a PR or push would produce. Because CI renders only `values-dev.yaml`, the production and staging values are still not rendered in CI.

---

## 11. Observations for the team

These come from reading the code. They are not defects I confirmed by running it.

1. **Demo credentials in git history (accepted risk).** An older commit of `README.txt` listed a demo login. The README no longer contains it. The remaining copies in git history need a purge through GitHub Support, which the repository owner has been asked to do. This is known and accepted until the purge is done, so it is not tracked as an open defect.
2. **Score cap vs. default weights.** The default contributions add to 140 against a cap of 100, so when several rules fire, their weights are compressed. This is probably intentional, but the team should confirm it.
3. **Per-instance state.** Metrics are in memory per instance.
4. **Sensitive logging.** `LogSensitiveData` writes full transaction results. Confirm it is disabled outside local and test environments.
5. **Rule description on disabled rules.** Disabled rules are stored with the description "Rule disabled", so the stored description does not say which rule it was. Only the code identifies it.
6. **AnalystOrAdmin role mapping.** An AnalystOrAdmin login receives both the Analyst and Admin roles. This means it can call Admin-only endpoints such as the load simulator, which is intended but worth remembering when the mixed login is issued.
7. **Producer coverage excluded (accepted).** `FraudProducer` needs a live Kafka broker, so it is excluded from the coverage measurement in `src/tests/coverlet.runsettings`. Its behaviour is exercised only indirectly, through the API tests. `FraudRepository` is now covered by integration tests that need a running PostgreSQL (see section 9.1).

---

## 12. Glossary

- **Transaction event:** the JSON message on the Kafka topic (`TransactionEvent` record).
- **Fraud event:** the stored evaluation of one transaction (`fraud_event` row, `FraudEventRecord` in code).
- **Rule result:** one rule's outcome for one fraud event (`fraud_rule_result` row, `FraudRuleSetRecord`).
- **DLT (dead-letter):** where messages go when they cannot be processed. Either the dead-letter Kafka topic (`TransactionTopicDtl`) or the `dlt_kafka` table.
- **Flag:** the boolean outcome of `score >= FlagThreshold`.
