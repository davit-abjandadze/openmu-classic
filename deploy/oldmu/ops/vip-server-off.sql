-- Takes the game server 1 (Goddard - VIP) out of the configuration; its endpoints and its VIP requirement go with it.
-- docker exec -i oldmu-database sh -c 'psql -U "$POSTGRES_USER" -d openmu -q' < vip-server-off.sql, right before a restart of the server.
-- Back again: vip-server-on.sql, then restart the server.
\set ON_ERROR_STOP on
BEGIN;
DELETE FROM config."GameServerDefinition" WHERE "Id" = '00000003-0001-0000-0000-000000000000' AND "ServerID" = 1;
DO $$ BEGIN
  IF (SELECT count(*) FROM config."GameServerDefinition") <> 1 OR (SELECT count(*) FROM config."GameServerEndpoint") <> 2 THEN
    RAISE EXCEPTION 'unexpected servers, nothing changed';
  END IF;
END $$;
COMMIT;
