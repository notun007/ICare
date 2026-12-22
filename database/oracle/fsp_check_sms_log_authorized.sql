CREATE PROCEDURE fsp_check_sms_log_authorized
(
    pbranch_id          IN  is_sms_nft_authorz_log.branch_id%TYPE,
    pqueue_id           IN  is_sms_nft_authorz_log.queue_id%TYPE,
    pfunction_id        IN  is_sms_nft_authorz_log.function_id%TYPE,
    pprimary_table_flag IN  is_sms_nft_authorz_log.primary_table_flag%TYPE,
    pstatus             OUT NUMBER
)
IS
BEGIN
    SELECT COUNT(*)
      INTO pstatus
      FROM is_sms_nft_authorz_log t
     WHERE t.branch_id = pbranch_id
       AND t.queue_id = pqueue_id
       AND t.function_id = pfunction_id
       AND t.primary_table_flag = pprimary_table_flag
       AND t.log_status = 'A'
       AND ROWNUM = 1;
END fsp_check_sms_log_authorized;
/
