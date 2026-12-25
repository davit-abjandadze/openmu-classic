-- Puts the game server 1 (Goddard - VIP) back. Its rate is 1, because VIP accounts get their 1.5x on every server (VipExperiencePlugIn).
\set ON_ERROR_STOP on
BEGIN;
INSERT INTO config."GameServerDefinition" ("Id", "ServerConfigurationId", "GameConfigurationId", "ServerID", "Description", "ExperienceRate", "PvpEnabled") VALUES ('00000003-0001-0000-0000-000000000000', '00000004-0000-0000-0000-000000000000', '00000001-0001-0000-0000-000000000000', 1, 'Server 1', 1.5, true);
INSERT INTO config."GameServerEndpoint" ("Id", "ClientId", "GameServerDefinitionId", "NetworkPort", "AlternativePublishedPort") VALUES ('00000005-0001-0000-0000-000000000000', '00000002-104d-0000-0000-000000000000', '00000003-0001-0000-0000-000000000000', 45903, 0);
INSERT INTO config."GameServerEndpoint" ("Id", "ClientId", "GameServerDefinitionId", "NetworkPort", "AlternativePublishedPort") VALUES ('00000005-0001-0001-0000-000000000000', '00000002-204d-0000-0000-000000000000', '00000003-0001-0000-0000-000000000000', 45904, 0);
INSERT INTO config."AttributeRequirement" ("Id", "AttributeId", "GameMapDefinitionId", "ItemDefinitionId", "SkillId", "SkillId1", "MinimumValue", "MinimumItemLevel", "GameServerDefinitionId") VALUES ('cc2ba201-0000-70ea-2198-33ee7afb6a57', '195474d6-59a2-4033-9c30-8628ecc0097e', NULL, NULL, NULL, NULL, 1, NULL, '00000003-0001-0000-0000-000000000000');
UPDATE config."GameServerDefinition" SET "ExperienceRate" = 1 WHERE "ServerID" = 1;
COMMIT;
