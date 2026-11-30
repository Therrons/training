terraform {
  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 5.0"
    }
    archive = {
      source  = "hashicorp/archive"
      version = "~> 2.4"
    }
  }
}

provider "aws" {
  region = "af-south-1"
}

# ══════════════════════════════════════════════════════════════════════════════
# VARIABLES - Fraud POC Secrets
# ══════════════════════════════════════════════════════════════════════════════

variable "db_username" {
  description = "Database username for fraud POC project"
  type        = string
  sensitive   = true
}

variable "db_password" {
  description = "Database password for fraud POC project"
  type        = string
  sensitive   = true
}

variable "kafka_user" {
  description = "Kafka username for fraud POC project"
  type        = string
  sensitive   = true
}

variable "kafka_password" {
  description = "Kafka admin password for fraud POC project"
  type        = string
  sensitive   = true
}

variable "api_username" {
  description = "API username for fraud POC project authentication"
  type        = string
  sensitive   = true
}

variable "api_password" {
  description = "API password for fraud POC project authentication"
  type        = string
  sensitive   = true
}

# ══════════════════════════════════════════════════════════════════════════════
# AWS SECRETS MANAGER - Reference Existing Secret
# Uses data source to reference existing secret instead of creating new one
# ══════════════════════════════════════════════════════════════════════════════

data "aws_secretsmanager_secret" "fraud_poc_secrets" {
  name = "fraud_poc_secrets"
}

# ══════════════════════════════════════════════════════════════════════════════
# SECRET ROTATION - Lambda that rotates fraud_poc_secrets every 11 months
# The function rotates API_PASSWORD only. Database and Kafka values are not rotated.
# ══════════════════════════════════════════════════════════════════════════════

variable "rotation_interval_days" {
  description = "Days between automatic rotations. 335 days is 11 months (Secrets Manager allows at most 365)"
  type        = number
  default     = 335
}

resource "aws_iam_role" "secret_rotation_lambda" {
  name = "fraud-poc-secret-rotation-lambda"
  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Effect    = "Allow"
        Principal = { Service = "lambda.amazonaws.com" }
        Action    = "sts:AssumeRole"
      }
    ]
  })

  tags = {
    Environment = "dev"
    ManagedBy   = "terraform"
    Project     = "fraud-poc-project"
  }
}

resource "aws_iam_role_policy_attachment" "secret_rotation_logs" {
  role       = aws_iam_role.secret_rotation_lambda.name
  policy_arn = "arn:aws:iam::aws:policy/service-role/AWSLambdaBasicExecutionRole"
}

resource "aws_iam_role_policy" "secret_rotation_secrets_access" {
  name = "RotateFraudPocSecrets"
  role = aws_iam_role.secret_rotation_lambda.id
  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid    = "RotateSecretVersions"
        Effect = "Allow"
        Action = [
          "secretsmanager:DescribeSecret",
          "secretsmanager:GetSecretValue",
          "secretsmanager:PutSecretValue",
          "secretsmanager:UpdateSecretVersionStage"
        ]
        Resource = data.aws_secretsmanager_secret.fraud_poc_secrets.arn
      }
    ]
  })
}

data "archive_file" "secret_rotation" {
  type        = "zip"
  source_dir  = "${path.module}/rotation_lambda"
  output_path = "${path.module}/build/rotation_lambda.zip"
}

resource "aws_lambda_function" "secret_rotation" {
  function_name    = "fraud-poc-secret-rotation"
  description      = "Rotates API_PASSWORD in fraud_poc_secrets"
  role             = aws_iam_role.secret_rotation_lambda.arn
  runtime          = "python3.12"
  handler          = "lambda_function.lambda_handler"
  filename         = data.archive_file.secret_rotation.output_path
  source_code_hash = data.archive_file.secret_rotation.output_base64sha256
  timeout          = 30

  tags = {
    Environment = "dev"
    ManagedBy   = "terraform"
    Project     = "fraud-poc-project"
  }

  depends_on = [
    aws_iam_role_policy_attachment.secret_rotation_logs,
    aws_iam_role_policy.secret_rotation_secrets_access
  ]
}

resource "aws_lambda_permission" "allow_secrets_manager_rotation" {
  statement_id  = "AllowSecretsManagerInvoke"
  action        = "lambda:InvokeFunction"
  function_name = aws_lambda_function.secret_rotation.function_name
  principal     = "secretsmanager.amazonaws.com"
  source_arn    = data.aws_secretsmanager_secret.fraud_poc_secrets.arn
}

resource "aws_secretsmanager_secret_rotation" "fraud_poc_secrets" {
  secret_id           = data.aws_secretsmanager_secret.fraud_poc_secrets.arn
  rotation_lambda_arn = aws_lambda_function.secret_rotation.arn

  # Without this, Secrets Manager rotates as soon as rotation is enabled.
  # false keeps the current password until the first scheduled rotation.
  rotate_immediately = false

  rotation_rules {
    automatically_after_days = var.rotation_interval_days
  }

  depends_on = [aws_lambda_permission.allow_secrets_manager_rotation]
}

# ══════════════════════════════════════════════════════════════════════════════
# IAM ROLE: fraud-poc-aws-role
# ══════════════════════════════════════════════════════════════════════════════

resource "aws_iam_role" "fraud_POC_role" {
  name               = "fraud-poc-aws-role"
  description        = "GitHub Actions role for fraud POC project with Terraform execution capabilities"
  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Effect = "Allow"
        Principal = {
          Federated = "arn:aws:iam::060440565535:oidc-provider/token.actions.githubusercontent.com"
        }
        Action = "sts:AssumeRoleWithWebIdentity"
        Condition = {
          StringEquals = {
            "token.actions.githubusercontent.com:aud" = "sts.amazonaws.com"
          }
          StringLike = {
            "token.actions.githubusercontent.com:sub": "repo:Therrons/training:*"
          }
        }
      }
    ]
  })

  tags = {
    Environment = "dev"
    ManagedBy   = "terraform"
    Project     = "fraud-poc-project"
  }

  depends_on = [
    data.aws_secretsmanager_secret.fraud_poc_secrets
  ]
}

# ══════════════════════════════════════════════════════════════════════════════
# INLINE POLICY 1: ReadFraudPocSecrets
# Allows reading the fraud_poc_secrets from AWS Secrets Manager
# ══════════════════════════════════════════════════════════════════════════════

resource "aws_iam_role_policy" "read_fraud_poc_secrets" {
  name   = "ReadFraudPocSecrets"
  role   = aws_iam_role.fraud_POC_role.id
  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid    = "AllowReadFraudPOCSecrets"
        Effect = "Allow"
        Action = [
          "secretsmanager:GetSecretValue",
          "secretsmanager:DescribeSecret"
        ]
        Resource = [
          data.aws_secretsmanager_secret.fraud_poc_secrets.arn
        ]
      }
    ]
  })
}

# ══════════════════════════════════════════════════════════════════════════════
# INLINE POLICY 2: TerraformExecution
# Allows running Terraform with permissions to manage secrets and IAM roles
# ══════════════════════════════════════════════════════════════════════════════

resource "aws_iam_role_policy" "terraform_execution" {
  name   = "TerraformExecution"
  role   = aws_iam_role.fraud_POC_role.id
  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid    = "ManageSecrets"
        Effect = "Allow"
        Action = [
          "secretsmanager:CreateSecret",
          "secretsmanager:UpdateSecret",
          "secretsmanager:DeleteSecret",
          "secretsmanager:GetSecretValue",
          "secretsmanager:DescribeSecret",
          "secretsmanager:ListSecrets",
          "secretsmanager:TagResource",
          "secretsmanager:UntagResource"
        ]
        Resource = "*"
      },
      {
        Sid    = "ManageIAMRoles"
        Effect = "Allow"
        Action = [
          "iam:CreateRole",
          "iam:GetRole",
          "iam:UpdateAssumeRolePolicy",
          "iam:DeleteRole",
          "iam:PutRolePolicy",
          "iam:DeleteRolePolicy",
          "iam:GetRolePolicy",
          "iam:ListRolePolicies",
          "iam:AttachRolePolicy",
          "iam:DetachRolePolicy",
          "iam:ListAttachedRolePolicies",
          "iam:ListRoles",
          "iam:TagRole",
          "iam:UntagRole"
        ]
        Resource = "*"
      },
      {
        Sid    = "ListOIDCProviders"
        Effect = "Allow"
        Action = [
          "iam:ListOpenIDConnectProviders"
        ]
        Resource = "*"
      }
    ]
  })
}

# ══════════════════════════════════════════════════════════════════════════════
# OUTPUTS - IAM Role
# ══════════════════════════════════════════════════════════════════════════════

output "role_arn" {
  description = "ARN of the fraud-poc-aws-role"
  value       = aws_iam_role.fraud_POC_role.arn
}

output "role_name" {
  description = "Name of the fraud-poc-aws-role"
  value       = aws_iam_role.fraud_POC_role.name
}

output "role_id" {
  description = "ID of the fraud-poc-aws-role"
  value       = aws_iam_role.fraud_POC_role.id
}

# ══════════════════════════════════════════════════════════════════════════════
# OUTPUTS - Secrets
# ══════════════════════════════════════════════════════════════════════════════

output "fraud_poc_secrets_arn" {
  description = "ARN of the fraud_poc_secrets secret"
  value       = data.aws_secretsmanager_secret.fraud_poc_secrets.arn
  sensitive   = true
}

output "fraud_poc_secrets_name" {
  description = "Name of the fraud_poc_secrets secret"
  value       = data.aws_secretsmanager_secret.fraud_poc_secrets.name
}

output "fraud_poc_secrets_keys" {
  description = "Keys contained in the fraud_poc_secrets secret"
  value = {
    db_username    = "username value"
    db_password    = "password value"
    kafka_user     = "kafka user value"
    kafka_password = "kafka password value"
    api_username   = "api username value"
    api_password   = "api password value"
  }
  sensitive = true
}

output "all_resources_summary" {
  description = "Summary of all created resources"
  value = {
    iam_role             = aws_iam_role.fraud_POC_role.name
    inline_policies      = ["ReadFraudPocSecrets", "TerraformExecution"]
    secret_name          = data.aws_secretsmanager_secret.fraud_poc_secrets.name
    secret_keys          = ["db_username", "db_password", "kafka_user", "kafka_password", "api_username", "api_password"]
    total_resources      = 3
    region               = "af-south-1"
  }
}