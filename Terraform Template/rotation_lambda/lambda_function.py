"""
Secrets Manager rotation function for the fraud_poc_secrets secret.

The secret is a single JSON object with these keys:
    DB_USERNAME, DB_PASSWORD, KAFKA_USER, KAFKA_PASSWORD, API_USERNAME, API_PASSWORD

What this function rotates:
    API_PASSWORD only - a new random value is written to the secret.
    The API reads it when it is deployed (deploy-https.ps1), so the new value
    takes effect at the next deployment.

What this function does NOT touch:
    DB_USERNAME / DB_PASSWORD   - rotated by the DBA, not by this function.
    KAFKA_USER / KAFKA_PASSWORD - the broker's SASL users are not changed here.
    API_USERNAME                - kept as it is.

The four steps follow the Secrets Manager rotation protocol:
    createSecret -> setSecret -> testSecret -> finishSecret
setSecret and testSecret have nothing to do for this secret, because no
other system is changed. They are kept so the protocol is complete.
"""

import json
import logging
import secrets
import string

import boto3

logger = logging.getLogger()
logger.setLevel(logging.INFO)

ROTATED_KEY = "API_PASSWORD"
PASSWORD_ALPHABET = string.ascii_letters + string.digits
PASSWORD_LENGTH = 40

sm = boto3.client("secretsmanager")


def lambda_handler(event, context):
    arn = event["SecretId"]
    token = event["ClientRequestToken"]
    step = event["Step"]

    metadata = sm.describe_secret(SecretId=arn)
    if not metadata.get("RotationEnabled"):
        raise ValueError(f"Rotation is not enabled for {arn}")

    versions = metadata["VersionIdsToStages"]
    if token not in versions:
        raise ValueError(f"Secret version {token} has no staging label for this rotation")
    if "AWSCURRENT" in versions[token]:
        logger.info("Version %s is already AWSCURRENT, nothing to do", token)
        return
    if "AWSPENDING" not in versions[token]:
        raise ValueError(f"Secret version {token} is not AWSPENDING")

    if step == "createSecret":
        create_secret(arn, token)
    elif step == "setSecret":
        logger.info("setSecret: no external system to update for API_PASSWORD")
    elif step == "testSecret":
        test_secret(arn, token)
    elif step == "finishSecret":
        finish_secret(arn, token, versions)
    else:
        raise ValueError(f"Unknown rotation step: {step}")


def get_version(arn, stage=None, version_id=None):
    kwargs = {"SecretId": arn}
    if version_id:
        kwargs["VersionId"] = version_id
    else:
        kwargs["VersionStage"] = stage
    return json.loads(sm.get_secret_value(**kwargs)["SecretString"])


def generate_password():
    return "".join(secrets.choice(PASSWORD_ALPHABET) for _ in range(PASSWORD_LENGTH))


def create_secret(arn, token):
    try:
        # Already created on an earlier attempt for this token
        sm.get_secret_value(SecretId=arn, VersionId=token, VersionStage="AWSPENDING")
        logger.info("Pending version already exists for token %s", token)
        return
    except sm.exceptions.ResourceNotFoundException:
        pass

    # Copy every current value, then replace only API_PASSWORD.
    pending = dict(get_version(arn, "AWSCURRENT"))
    pending[ROTATED_KEY] = generate_password()

    sm.put_secret_value(
        SecretId=arn,
        ClientRequestToken=token,
        SecretString=json.dumps(pending),
        VersionStages=["AWSPENDING"],
    )
    logger.info("Created pending secret version %s", token)


def test_secret(arn, token):
    pending = get_version(arn, version_id=token)
    if not pending.get(ROTATED_KEY):
        raise ValueError(f"Pending version has no {ROTATED_KEY} value")
    logger.info("Pending version contains a new %s", ROTATED_KEY)


def finish_secret(arn, token, versions):
    current_version = None
    for version_id, stages in versions.items():
        if "AWSCURRENT" in stages:
            current_version = version_id
            break

    sm.update_secret_version_stage(
        SecretId=arn,
        VersionStage="AWSCURRENT",
        MoveToVersionId=token,
        RemoveFromVersionId=current_version,
    )
    logger.info("Moved AWSCURRENT to version %s", token)
