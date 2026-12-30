Setup Instructions
==================

1. Install Desktop Rancher and pgAdmin 4 to use for postgreSql
2. Download source code from Github
3. In C# ensure the 'fraud_poc_project' is set as 'Start up'

   otherwise you will get an ERROR:
   "A project with an Output Type of Class Library cannot be started directly."

4. Install Traefik and postgreSql:
   docker-compose -f scripts\docker-compose.traefik.postgresql.yml --project-directory . up -d

   Remove Traefik and postgreSql:
   docker-compose -f scripts\docker-compose.traefik.postgresql.yml --project-directory . down -v
   
5. Check the 'Testing_deployed_App.docx' for the urls for the
   postgreSql and Traefik to ensure they have an user interface
6. Run C# solution locally to ensure it can connect and do local testing
7. Create the application secret (once per PC, and again if the cluster is rebuilt):
   .\scripts\create-sealed-secrets.ps1
   It asks for the database, Kafka and API credentials. kubeseal.exe must be in the tools folder (or on your PATH).
   up-local.ps1 runs this step for you when the secret is missing.

8. Run .\scripts\deploy-https.ps1 as ADMINISTRATOR in powershell to install the C# solution into Rancher Desktop

   NOTE: .\scripts\deploy-https.ps1 only installs the docker image from Docker Hub to Rancher Desktop
         It DOES NOT upload the latest docker image from your PC to Docker Hub.

         Uploading the docker image to docker hub is done when merging the code into the 'develop' branch in github.
         
         So if you have made code changes but not uploaded it to Docker Hub then this script
         will just pull the old code (last updated Docker Image) from Docker Hub
   
9. When the C# app is installed in Rancher Desktop run 'https://localhost/swagger/index.html' in your browser
10. For the Fraud Login endpoint supply the
   Username
   and
   Password

   Press 'Authorize' and paste generated token

11.When running Unit Test in C# ensure PostgreSQL and Kafka is running   



Test Metrics
============
1. login in to obtain token apply
2. take snapshot
3. load simulator
4. check stats

