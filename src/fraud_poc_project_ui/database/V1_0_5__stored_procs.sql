/**================================**===================================================**/
-- sp_insert_dlt_error - capture Kafka messages that could not be processed
/**================================**===================================================**/
CREATE OR REPLACE PROCEDURE "${Schema}".sp_insert_dlt_error(
    IN topic_data      text,
    IN topic_schema    varchar(250),
    IN topic_name      varchar(250),
    IN topic_dlt_name  varchar(250),
    IN message_data    text,
    IN error           varchar(2000)
)
LANGUAGE 'plpgsql'
AS $BODY$
BEGIN
    INSERT INTO "${Schema}".dlt_kafka
        (topic_data, topic_schema, topic_name, topic_dlt_name, message_data, error)
    VALUES
        (topic_data, topic_schema, topic_name, topic_dlt_name, message_data, error);
END;
$BODY$;

ALTER PROCEDURE "${Schema}".sp_insert_dlt_error(text, varchar, varchar, varchar, text, varchar)
    OWNER TO "${db_user}";


/**================================**===================================================**/
-- sp_insert_fraud_event - persist a processed fraud event and its rule results
/**================================**===================================================**/
/**================================**===================================================**/
-- sp_insert_fraud_event - persist a processed fraud event and its rule results
-- Modified with UPSERT logic to handle duplicate transaction_ids gracefully
/**================================**===================================================**/
-- The parameter list changes, so the previous overload is dropped first (PostgreSQL keys on input types).
DROP PROCEDURE IF EXISTS "${Schema}".sp_insert_fraud_event(
    varchar, uuid, varchar, varchar, numeric, varchar,
    varchar, varchar, varchar, varchar, varchar, timestamp with time zone, boolean, numeric, text);

CREATE OR REPLACE PROCEDURE "${Schema}".sp_insert_fraud_event(
    IN p_kafka_topic        varchar(250),
    IN p_transaction_id     uuid,
    IN p_customer_id        varchar(100),
    IN p_account_id         varchar(100),
    IN p_amount             numeric(18,2),
    IN p_currency           varchar(10),
    IN p_merchant_name      varchar(250),
    IN p_merchant_category  varchar(100),
    IN p_transaction_type   varchar(50),
    IN p_channel            varchar(50),
    IN p_country_code       varchar(10),
    IN p_transaction_time   timestamp with time zone,
    IN p_is_flagged         boolean,
    IN p_fraud_score        numeric(5,2),
    IN p_flagged_reason     text,
    IN p_rules_config_hash  varchar(64),
    OUT p_fraud_event_id    bigint
)
LANGUAGE 'plpgsql'
AS $BODY$
BEGIN
    -- Use INSERT...ON CONFLICT to upsert: insert if new, update fraud evaluation if duplicate exists
    INSERT INTO "${Schema}".fraud_event (
        kafka_topic, transaction_id, customer_id, account_id,
        amount, currency, merchant_name, merchant_category,
        transaction_type, channel, country_code, transaction_time,
        is_flagged, fraud_score, flagged_reason, rules_config_hash
    )
    VALUES (
        p_kafka_topic, p_transaction_id, p_customer_id, p_account_id,
        p_amount, p_currency, p_merchant_name, p_merchant_category,
        p_transaction_type, p_channel, p_country_code, p_transaction_time,
        p_is_flagged, p_fraud_score, p_flagged_reason, p_rules_config_hash
    )
    -- If transaction_id already exists (conflict on unique constraint), update only the fraud evaluation fields
    ON CONFLICT (transaction_id) DO UPDATE SET
        is_flagged = EXCLUDED.is_flagged,
        fraud_score = EXCLUDED.fraud_score,
        flagged_reason = EXCLUDED.flagged_reason,
        rules_config_hash = EXCLUDED.rules_config_hash
    RETURNING id INTO p_fraud_event_id;
END;
$BODY$;

ALTER PROCEDURE "${Schema}".sp_insert_fraud_event(
    varchar, uuid, varchar, varchar, numeric, varchar,
    varchar, varchar, varchar, varchar, varchar, timestamp with time zone, boolean, numeric, text, varchar)
    OWNER TO "${db_user}";


-- sp_insert_fraud_rule_result is defined in V1_0_7__rule_result_idempotency.sql.
