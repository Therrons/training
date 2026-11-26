System Detail and Overview
==========================
The 'SOLUTION_OVERVIEW.md' document describes how the Fraud Detection PoC consumes categorised transaction events from Kafka,
scores each one against seven configurable fraud rules (five per transaction, two that use the customer's recent history),
and stores the flagged and unflagged results in PostgreSQL, where they can be queried through a JWT-protected REST API.
The overview explains this in detail, covering the processing flow, validation, schema and idempotency, API contract,
configuration, observability, testing and deployment.



System Prerequisites
====================
 - Traefik v3.6
 - bitnamilegacy/kafka:3.9.0
 - provectuslabs/kafka-ui:latest
 - postgres:16-alpine

The docker-compose file in the 'System Prerequisites' folder contains the necessary
packages to install and should you wish to do so you yourself you can run the below -

Install Kafka, Traefik and postgreSql:  docker-compose -f docker-compose.kafka.traefik.postgresql.yml up -d

Remove Kafka, Traefik and postgreSql:   docker-compose -f docker-compose.kafka.traefik.postgresql.yml down -v

Ports used by the compose file:
 - 80    Traefik entry point
 - 8080  Traefik dashboard
 - 8081  Kafka UI
 - 9092  Kafka (PLAINTEXT, for local use)
 - 9094  Kafka (SASL_PLAINTEXT)
 - 5432  PostgreSQL



Setup Instructions
==================
1. Install Desktop Rancher and pgAdmin 4 to use for postgreSql
2. Download source code from Github
3. In C# ensure the 'fraud_poc_project' is set as 'Start up'
   otherwise you will get an ERROR:
   "A project with an Output Type of Class Library cannot be started directly."

4. Run C# solution locally to ensure it can connect and do local testing.
   Run with the 'LOC' environment. The RELEASE environment refuses to start unless AllowedHosts
   lists the host names the API is served on, and it requires TLS to the database and SASL to Kafka.

5. Included is the .\deploy-https.ps1 script should you wish to install the latest docker image to Rancher Desktop,
   instead of using the github workflow in the github Actions.

   This script is for assistance and in no way a requirement. It reads the database and Kafka credentials from
   AWS Secrets Manager, so when asked for aws credentials run 'aws configure' and supply the credentials for the
   aws-sbx-general -> 060440565535-sbxgen-c-dev-role

   the region        = af-south-1
   the output format = json

   NOTE: .\deploy-https.ps1 only installs the docker image from Docker Hub to Rancher Desktop.
         It **DOES NOT** upload the latest docker image from your PC to Docker Hub.

         The docker image is built and uploaded to Docker Hub by the GitHub workflow when code is pushed to the
         'develop', 'Docker' or 'K8s' branches.

         If you have made code changes but not uploaded it to Docker Hub then this script
         will just pull the old code (last updated Docker Image) from Docker Hub

6. Once the docker image has been promoted to Rancher Desktop or you have the solution running locally you can refer to
   the 'Testing_deployed_App.md' as guide to test the running application.

7. For the Fraud Login endpoint, use the API_USERNAME and API_PASSWORD from the team's AWS secret (ask the team lead).
   Local runs read them from secrets.json. Do not store passwords in this file or in the repository.

   Press 'Authorize' and paste generated token

8. Unit tests need no infrastructure. Integration tests (tagged Category=Integration) need PostgreSQL and Kafka
   running, and read their connection settings from the FRAUD_IT_* environment variables.


Test Metrics
============
1. Log in to obtain a token (POST api/fraud/login)
2. Take a snapshot (GET api/metrics/snapshot). Requires the Analyst or Tester role.
3. Run the load simulator (POST api/load/simulate). Requires the Analyst or Admin role.
4. Check the stats (GET api/metrics/summary)
