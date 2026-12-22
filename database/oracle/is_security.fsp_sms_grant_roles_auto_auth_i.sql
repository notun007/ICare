-- Replace only this member in the IS_SECURITY package body. No spec change.
-- On failure callers must catch ORA-20871. OUT parameters are not returned on an exception.
PROCEDURE fsp_sms_grant_roles_auto_auth_i
(
    psecu_admin_id1    IN NVARCHAR2,
    psecu_admin_id2    IN NVARCHAR2,
    puser_id           IN NVARCHAR2,
    prole_name         IN NVARCHAR2,
    pverification_flag IN NVARCHAR2,
    pqueue_id          IN VARCHAR2,
    pstatus            OUT NUMBER
) IS
    vrowid ROWID;
    vbranch_id sms_user_profile.home_branch_id%TYPE;
    v_errorcode NUMBER;
    v_errormsg NVARCHAR2(4000);
    v_stage VARCHAR2(32) := 'INSERT_ROLE';
    v_code NUMBER;
    v_confirmed NUMBER;
BEGIN
    pstatus := 0;
    BEGIN
        INSERT INTO sms_grant_roles
            (user_id, role_name, make_by1, make_by2, make_dt, auth_status_id, verification_flag, last_action)
        VALUES
            (puser_id, UPPER(prole_name), psecu_admin_id1, psecu_admin_id2, SYSDATE, 'U', pverification_flag, 'ADD')
        RETURNING ROWID INTO vrowid;
    EXCEPTION
        WHEN DUP_VAL_ON_INDEX THEN
            -- Only an already authorized, verified ALL_TRX ADD satisfies this request.
            -- Never update an existing grant or approve a pending row here.
            SELECT COUNT(*) INTO v_confirmed
              FROM sms_grant_roles r
             WHERE r.user_id = puser_id
               AND r.role_name = UPPER(prole_name)
               AND r.role_name = 'ALL_TRX'
               AND r.auth_status_id = 'A'
               AND r.verification_flag = pverification_flag
               AND pverification_flag = '1'
               AND r.last_action = 'ADD';
            IF v_confirmed = 1 THEN
                pstatus := 1;
                RETURN;
            END IF;
            RAISE;
    END;

    v_stage := 'LOOKUP_PROFILE';
    SELECT p.home_branch_id INTO vbranch_id
    FROM sms_user_profile p WHERE p.user_id = puser_id;

    v_stage := 'WRITE_LOG';
    is_admin.is_sms_nft_authorz_log_i(
        puser_id => psecu_admin_id1, pbranch_id => vbranch_id,
        pqueue_id => pqueue_id, pfunction_id => '0633010',
        ptable_name => 'SMS_GRANT_ROLES', ptable_rowid => vrowid,
        pcolumn_name => NULL, pdata_type => 'CHAR', pold_value => NULL,
        pnew_value => NULL, paction_status => 'ADD',
        premarks => 'User Id: ' || puser_id, pprimary_table_flag => 1,
        pverification_flag => '1', papp_method_id => NULL, pclient_id => NULL
    );

    v_stage := 'AUTHORIZE_ROLE';
    -- Existing identity mapping retained for review by the package owner.
    is_admin.authorize_is_sms_nft_auth_dec(
        puser_id => puser_id, pbranch_id => vbranch_id, pqueue_id => pqueue_id,
        pauthdecln => 'A', puserid2 => 'lutful.it01',
        perrorcode => v_errorcode, perrormsg => v_errormsg
    );
    IF v_errorcode <> 0 THEN
        raise_application_error(-20872, 'Authorization returned code ' || v_errorcode);
    END IF;

    -- ADD can leave v_errorcode NULL. Confirm the exact inserted row before reporting success.
    v_stage := 'VERIFY_ROLE';
    SELECT COUNT(*) INTO v_confirmed
    FROM sms_grant_roles r
    WHERE r.ROWID = vrowid AND r.auth_status_id = 'A';
    IF v_confirmed <> 1 THEN
        raise_application_error(-20873, 'Role was not authorized');
    END IF;
    pstatus := 1;
EXCEPTION
    WHEN OTHERS THEN
        -- PL/SQL reports NO_DATA_FOUND as +100.
        v_code := CASE WHEN SQLCODE = 100 THEN -1403 ELSE SQLCODE END;
        ROLLBACK;
        raise_application_error(-20871, 'ICARE_GRANT|' || v_stage || '|' || v_code ||
            '|' || NVL(TO_CHAR(v_errorcode), 'NULL') || '|', TRUE);
END fsp_sms_grant_roles_auto_auth_i;
