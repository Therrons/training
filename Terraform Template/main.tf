terraform {
  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 5.0"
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

variable "developer_sso_role_arn_pattern" {
  description = "ARN of the SSO-backed IAM role allowed to assume fraud-poc-aws-role (the developer's Identity Center role). If the Identity Center permission set is reassigned, the hash suffix changes and this must be updated."
  type        = string
  default     = "arn:aws:iam::060440565535:role/aws-reserved/sso.amazonaws.com/eu-west-1/AWSReservedSSO_060440565535-sbxgen-c-dev-role_669323f14b1511f0"
}

# ══════════════════════════════════════════════════════════════════════════════
# AWS SECRETS MANAGER - Reference Existing Secret
# Uses data source to reference existing secret instead of creating new one
# ══════════════════════════════════════════════════════════════════════════════

data "aws_secretsmanager_secret" "fraud_poc_secrets" {
  name = "fraud_poc_secrets"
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
      },
      {
        Sid       = "AllowDeveloperSsoAssume"
        Effect    = "Allow"
        Principal = {
          AWS = "arn:aws:iam::060440565535:root"
        }
        Action    = "sts:AssumeRole"
        Condition = {
          ArnLike = {
            "aws:PrincipalArn" = var.developer_sso_role_arn_pattern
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