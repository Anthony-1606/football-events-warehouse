-- One schema per warehouse layer:
--   etl  -> load bookkeeping (which files were loaded, when, how long)
--   stg  -> staging tables, a flat copy of what was read from JSON
--   core -> clean dimensional model (dimensions + facts)
--   mart -> views and inline functions for analysis and the API
-- CREATE SCHEMA must be the only statement in its batch, hence the dynamic SQL inside the guards.

IF SCHEMA_ID(N'etl') IS NULL
    EXEC (N'CREATE SCHEMA etl AUTHORIZATION dbo;');

IF SCHEMA_ID(N'stg') IS NULL
    EXEC (N'CREATE SCHEMA stg AUTHORIZATION dbo;');

IF SCHEMA_ID(N'core') IS NULL
    EXEC (N'CREATE SCHEMA core AUTHORIZATION dbo;');

IF SCHEMA_ID(N'mart') IS NULL
    EXEC (N'CREATE SCHEMA mart AUTHORIZATION dbo;');
