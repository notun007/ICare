-- OBSOLETE PROPOSAL ONLY. Do not deploy. The API uses a read-only recipient query.
-- Existing IS_ADMIN package body member. Replace only this procedure; retain the package specification.
  PROCEDURE get_is_sms_nft_authorz_log_ibu
  (
    pbranch_id                  IN NVARCHAR2
     ,puser_id                    IN NVARCHAR2
     ,pfunction                   IN NVARCHAR2
     ,plog_status                 IN NVARCHAR2
     ,pVERIFICATION_FLAG IN NVARCHAR2   -- Asad added for new process
     ,psms_nft_authorz_log_cursor OUT SYS_REFCURSOR
  ) IS

    -- Variable Declarations
    v_home_branch_id NVARCHAR2(6);
    v_bus_rule_value PLS_INTEGER := 0;
     v_branch_id NVARCHAR2(6);
    -- USER HOME BRANCH

  BEGIN


    --TEST
    INSERT INTO USER_VERYFY_AUTH_REQ_PARAM_TEST
    (
        BRANCH_ID,
        USER_ID,
        FUNCTION_ID,
        LOG_STATUS,
        VERIFICATION_FLAG,
        SP_NAME,
        MAKE_DT
    )
    VALUES
    (
        pbranch_id,
        puser_id,
        pfunction,
        plog_status,
        pVERIFICATION_FLAG,
        'get_is_sms_nft_authorz_log_ibu',
        SYSDATE
    );
    COMMIT;


    BEGIN
      /*SELECT t.bus_rule_value
      INTO   v_bus_rule_value
      FROM   bu_bus_rule_config t
      WHERE  t.bus_rule_id = 3;
    EXCEPTION
      WHEN no_data_found THEN*/
        v_bus_rule_value := 0;
    END;

    SELECT home_branch_id INTO v_home_branch_id FROM sms_user_profile WHERE user_id = puser_id;

    -- Asad added bellow conditional block for supporting all branches to single Admin user
    if(pVERIFICATION_FLAG='1') then
    v_branch_id := '';
    else
    v_branch_id := pbranch_id;
    end if;

    IF v_home_branch_id = pbranch_id
    THEN

      IF pfunction IS NULL
      THEN

        OPEN psms_nft_authorz_log_cursor FOR
          SELECT a.branch_id
              ,a.queue_id
              ,a.function_id
              ,a.table_name
              ,a.table_rowid
              ,a.column_name
              ,a.data_type
              ,a.old_value
              ,a.new_value
              ,a.action_status
              ,a.remarks
              ,a.make_by
              ,a.make_dt
              ,a.auth_1st_by
              ,a.auth_2nd_by
              ,a.auth_1st_dt
              ,a.auth_2nd_dt
              ,a.primary_table_flag
              ,a.log_status
              ,c.target_path
              ,c.function_nm
              ,m.menu_id
               ,a.app_method_id  --added salekin
                ,profile.user_id AS profile_user_id
      ,profile.acc_no AS acc_no
      ,profile.email_address AS email_address
      ,profile.is_user_creation_email_sent AS is_user_creation_email_sent
FROM   is_sms_nft_authorz_log a
LEFT JOIN sms_user_profile profile
       ON a.function_id = '0633011'
      AND a.table_name = 'SMS_USER_PROFILE'
      AND a.action_status = 'ADD'
      AND a.primary_table_flag = 1
      AND a.log_status = 'U'
      AND ROWIDTOCHAR(profile.ROWID) = ROWIDTOCHAR(a.table_rowid)
              ,bu_sms_function         c
              ,bu_sms_menu             m
           WHERE  a.branch_id = nvl(v_branch_id, a.branch_id)  -- Asad added nvl for supporting all branches to single Admin user, Previous code/condition (a.branch_id = pbranch_id)
            AND (a.make_by <> puser_id or a.make_by is null)   --Asad Added
            AND (a.verification_by <> puser_id or a.verification_by is null)   --Asad Added
          AND    a.log_status = plog_status
          AND    A.VERIFICATION_FLAG = pVERIFICATION_FLAG   --Asad Added
          AND    a.primary_table_flag <> 0
          AND    a.function_id = c.function_id
          AND    m.function_id = c.function_id
          AND    (v_bus_rule_value = 0 OR a.make_by != puser_id)
          AND    a.function_id IN
               (SELECT bu_sms_function.function_id
               FROM   sms_grant_roles
               INNER  JOIN sms_role
               ON     sms_role.role_name = sms_grant_roles.role_name
               INNER  JOIN sms_role_functions
               ON     sms_role.role_name = sms_role_functions.role_name
               INNER  JOIN bu_sms_function
               ON     bu_sms_function.function_id = sms_role_functions.function_id
               WHERE  bu_sms_function.function_group_id = 2 or bu_sms_function.function_group_id = 3 --Asad added last or condition for user auth-- {3= Banking Function}
               AND    sms_grant_roles.user_id = puser_id
               AND    sms_role_functions.allow_maint_auth_flag = 1
               UNION ALL
               SELECT bu_sms_function.function_id
               FROM   sms_grant_functions
               INNER  JOIN bu_sms_function
               ON     bu_sms_function.function_id = sms_grant_functions.function_id
               WHERE  bu_sms_function.function_group_id = 2 or bu_sms_function.function_group_id = 3 --Asad added last or condition for user auth
               AND    sms_grant_functions.user_id = puser_id
               AND    sms_grant_functions.allow_maint_auth_flag = 1)
          ORDER  BY c.function_nm
               ,a.make_by
               ,a.make_dt
               ,a.remarks;
      ELSE
        OPEN psms_nft_authorz_log_cursor FOR
          SELECT a.branch_id
              ,a.queue_id
              ,a.function_id
              ,a.table_name
              ,a.table_rowid
              ,a.column_name
              ,a.data_type
              ,a.old_value
              ,a.new_value
              ,a.action_status
              ,a.remarks
              ,a.make_by
              ,a.make_dt
              ,a.auth_1st_by
              ,a.auth_2nd_by
              ,a.auth_1st_dt
              ,a.auth_2nd_dt
              ,a.primary_table_flag
              ,a.log_status
              ,c.target_path
              ,c.function_nm
              ,m.menu_id
               ,a.app_method_id  --added salekin
                ,profile.user_id AS profile_user_id
      ,profile.acc_no AS acc_no
      ,profile.email_address AS email_address
      ,profile.is_user_creation_email_sent AS is_user_creation_email_sent
FROM   is_sms_nft_authorz_log a
LEFT JOIN sms_user_profile profile
       ON a.function_id = '0633011'
      AND a.table_name = 'SMS_USER_PROFILE'
      AND a.action_status = 'ADD'
      AND a.primary_table_flag = 1
      AND a.log_status = 'U'
      AND ROWIDTOCHAR(profile.ROWID) = ROWIDTOCHAR(a.table_rowid)
              ,bu_sms_function         c
              ,bu_sms_menu             m
           WHERE  a.branch_id = nvl(v_branch_id, a.branch_id)  -- Asad added nvl for supporting all branches to single Admin user, Previous code/condition (a.branch_id = pbranch_id)
             AND (a.make_by <> puser_id or a.make_by is null)   --Asad Added
             AND (a.verification_by <> puser_id or a.verification_by is null)   --Asad Added
          AND    a.log_status = plog_status
          AND    A.VERIFICATION_FLAG = pVERIFICATION_FLAG    --Asad Added
          AND    a.primary_table_flag <> 0
          AND    a.function_id = c.function_id
          AND    m.function_id = c.function_id
          AND    (v_bus_rule_value = 0 OR a.make_by != puser_id)
          AND    a.function_id IN
               (SELECT bu_sms_function.function_id
               FROM   sms_grant_roles
               INNER  JOIN sms_role
               ON     sms_role.role_name = sms_grant_roles.role_name
               INNER  JOIN sms_role_functions
               ON     sms_role.role_name = sms_role_functions.role_name
               INNER  JOIN bu_sms_function
               ON     bu_sms_function.function_id = sms_role_functions.function_id
               WHERE  bu_sms_function.function_group_id = 2 or bu_sms_function.function_group_id = 3         -- {3= Banking Function}
               AND    sms_grant_roles.user_id = puser_id
               AND    sms_role_functions.allow_maint_auth_flag = 1
               UNION ALL
               SELECT bu_sms_function.function_id
               FROM   sms_grant_functions
               INNER  JOIN bu_sms_function
               ON     bu_sms_function.function_id = sms_grant_functions.function_id
               WHERE  bu_sms_function.function_group_id = 2 or bu_sms_function.function_group_id = 3
               AND    sms_grant_functions.user_id = puser_id
               AND    sms_grant_functions.allow_maint_auth_flag = 1)
          AND    a.function_id = pfunction
          ORDER  BY c.function_nm
               ,a.make_by
               ,a.make_dt
               ,a.remarks;
      END IF;
    END IF;

  END get_is_sms_nft_authorz_log_ibu;
