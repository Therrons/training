/**================================**=================================================**/
-- V1_0_8: shared login lockout state.
-- Lockout counts live in this table so every API instance enforces the same limits.
-- Keys are SHA-256 hashes of "username|client address", so no username or address is stored in plain text.
-- Safe to run repeatedly. Release builds do not run these scripts on start-up, so apply this once by hand
-- (replace ${Schema} with the configured schema, normally fr) before the first release start.
/**================================**=================================================**/

CREATE TABLE IF NOT EXISTS "${Schema}".login_attempt (
    attempt_key    varchar(64)  NOT NULL PRIMARY KEY,
    failure_count  integer      NOT NULL,
    window_start   timestamptz  NOT NULL,
    locked_until   timestamptz  NULL
);
