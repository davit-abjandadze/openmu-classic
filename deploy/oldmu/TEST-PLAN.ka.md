# Old MU — სრული ტესტის გეგმა (თამაში, საიტი, ბაზა, ადმინკა)

ეს ფაილი ცვლის `CLIENT-TEST.ka.md`-ს: თამაშის ნაწილი აქ განახლებულია ყველა იმ
ფუნქციით, რაც მას შემდეგ დაემატა (VIP, Magic Backpack, donations, /offlevel-ის
ლიმიტი, /pkclear, Castle Siege ერთ სერვერზე …).

ნიშნები: 🤖 — Claude-ს შეუძლია თავად გააკეთოს (build, ტესტები, SQL, curl);
👤 — შენ, კლიენტით ან ბრაუზერით. მონიშნე `[x]`-ით. ბაგზე ჩაწერე: რა გააკეთე,
რა მოხდა, რას ელოდი, რომელ სერვერზე (ლოკალური / live) და დრო.

## 0. წესები და გარემო

- **დესტრუქციული ტესტები მხოლოდ ლოკალურად** (დუპი, კლიენტის მოკვლა, სერვერის
  restart, ბაზის აღდგენა, map editor, Setup). live-ზე მხოლოდ smoke-ტესტი (ნაწილი 6).
- ლოკალური გარემო = **live ბაზის უახლესი dump-ის ასლი** ცალკე Postgres
  კონტეინერში, რომ რეალურ მონაცემებზე ვტესტოთ და live-ს არ შევეხოთ.
- ორი კლიენტი, ორი ანგარიში (ერთი GM, ერთი ჩვეულებრივი), IP-ლიმიტების ტესტზე
  მესამე ანგარიში და მეორე IP (მაგ. ტელეფონის hotspot).
- ლოგები: სერვერი `docker compose logs openmu-startup` / ლოკალურად `logs` საქაღალდე;
  კლიენტი `%APPDATA%\MuMain\Client-*\MuError.log`; საიტი `docker compose logs website`.
  ASP.NET-ის შეცდომების სანახავად: `Serilog__MinimumLevel__Override__Microsoft=Error`.
- რიგი: 1 → 2 → 3 → 4 → 5, ბოლოს 6. ყოველი deploy-ის შემდეგ მხოლოდ ნაწილი 6.

## 1. ავტომატური ტესტები და build 🤖

შედეგი 2026-12-01 (commit d92c71996): ✅ ყველაფერი გავიდა.

- [x] `dotnet build src/MUnique.OpenMU.sln` — 0 შეცდომა (62 warning)
- [x] `dotnet test src/MUnique.OpenMU.sln --no-build` — ~6000 ტესტი, 0 ჩავარდნილი,
      18 skipped (flaky `ControllerCreatedAfterDisposalIsDisposedAsync`-იც გავიდა)
- [x] `dotnet build website/OldMuSite` — 0 შეცდომა, 0 warning
- [x] build-ის შემდეგ `docs/Packets`, `ServerToClientPacketTests.cs`, `Web.Map.js`
      არ შეცვლილა (თუ შეიცვალა — აღდგენა, არ დაკომიტდეს)
- [x] **ცარიელი ბაზა:** ინიციალიზაცია 40 წამი, შეცდომა არ არის; მეორე start-ზე
      pending update 0. ⚠️ ახალი ინსტალაცია live-ისგან განსხვავდება — იხ. 2, "კოდი = live"
- [x] **live-ის ასლი:** 09:15-ის dump-ზე გაეშვა მხოლოდ "Classic: /pkclear cost"
      (config = 2,000,000,000), მეორე start-ზე pending 0; API key-ის გარეშე 401,
      ადმინკა → login. ცნობილი გაფრთხილებები: `libgssapi_krb5.so.2`, ორი
      `Unknown plugin type` (418a1e15…, 6b0e2d47…), Raklion "Selupan isn't configured"
      (Raklion გამორთულია — ნორმალურია)

## 2. ბაზა 🤖

### Backup და აღდგენა
- [x] `oldmu-backup`: ყოველ 6 სთ-ში (03/09/15/21:15 UTC), 20 ჩაწერილი, 0 FAILED,
      ფაილი ~1.5 MB, საქაღალდე 34 MB; დისკზე 75 GB თავისუფალი
- [ ] 14 დღეზე ძველის წაშლა — ჯერ ვერ შემოწმდება (პირველი backup 26 ნოემბრისაა),
      შემოწმდეს 10 დეკემბრის შემდეგ
- [x] **აღდგენის წვრთნა:** ბოლო backup → ახალი Postgres 18 → სერვერი დაიწყო,
      მონაცემები ადგილზეა. აღდგენა **3 წამი**. ⚠️ dump-ში არ არის DB-ის login
      role-ები — ახალ Postgres-ზე **ჯერ** უნდა შეიქმნას, თორემ სერვერი ვერ შევა:

      ```sql
      create database openmu;
      create role config  with login password 'config';
      create role account with login password 'account';
      create role friend  with login password 'friend';
      create role guild   with login password 'guild';
      ```
      მერე `pg_restore -U postgres -d openmu --no-owner <file>.dump`
- [x] **საიტის მონაცემები:** `website-data` (donation-orders.json, donation-settings.json,
      registrations.json, keys) სერვერზე ავტომატურად არ ინახება, ამიტომ
      `Pull-OldMuBackups.ps1` ყოველ გაშვებაზე მის არქივს D:-ზე იღებს
- [x] **ასლი სხვა მანქანაზე:** `D:\OldMuBackups` (ამ კომპიუტერის ცალკე HDD):
      `db\` = სერვერის ყველა dump (ზომა სერვერს ედრება), `website-data\` = არქივები,
      60 დღე, ჟურნალი `backup.log`. შემოწმდა: 20 dump, უახლესი dump-ის აღდგენა
      კითხულობს 135 ცხრილს, არქივში 4 ფაილია
- [ ] scheduled task (დღეში 4-ჯერ) ჩაირთვება `Register-OldMuBackupTask.ps1`-ით,
      მისი გაშვება შენ გჭირდება (ავტო რეჟიმმა task-ის შექმნა არ დამაშვა).
      მერე შემოწმდეს `backup.log`, რომ გაშვებები გრძელდება
- [ ] ⚠️ ასლი მხოლოდ მაშინ კეთდება, როცა ეს კომპიუტერი ჩართულია და შესულია
      მომხმარებელი; ღრუბლოვანი ასლი (მაგ. Google Drive) ჯერ არ არის

### მონაცემების მთლიანობა (SQL, live-ის ასლზე: 6 ანგარიში, 6 პერსონაჟი)
- [x] მოთამაშეების საცავებში ორი ნივთი ერთ slot-ზე არ დევს, ნივთები ერთმანეთს
      არ ფარავს, 8-უჯრიან ბადეს არ სცდება
- [x] +12-ზე მაღალი ნივთები მხოლოდ GM-ის `Admin`-ს აქვს (+15 Aura set, ring-ები —
      Season 6-ის ნივთები); ჩვეულებრივ მოთამაშეებს +11-ზე მაღალი არაფერი აქვთ
- [x] აკრძალული კლასი მხოლოდ GM-ის `Admin` (Dimension Master, ანგარიში negroid);
      საიტის რეიტინგში არ ჩანს
- [x] `InventoryExtensions`: 5 პერსონაჟს 4, ერთს 0
- [x] ზენი: უარყოფითი არსად; ლიმიტი int max (2,147,483,647)
- [x] VIP: 2 მოქმედი grant (პირველი მთავრდება 7 დეკ.), დუბლიკატი არ არის
- [ ] ადმინკის "VIP only" სია = 2 ანგარიში 👤
- [x] update-ები: live 166, ახალი ინსტალაცია 165, pending 0
- [ ] ⚠️ **ნარჩენები:** 101 საცავი პატრონის გარეშე, შიგ 3,785 ნივთი და 8.18B ზენი,
      + 42 ნივთი საცავის გარეშე. წაშლილი პერსონაჟების ნარჩენია
      (`DeleteCharacterAction` შლის პერსონაჟს, მაგრამ მის inventory-ს არა).
      მოთამაშე მათ ვერ მისწვდება, დუპი არ არის — მხოლოდ გასაწმენდია

### კოდი = live კონფიგურაცია (ახალი ინსტალაცია vs live-ის ასლი)
plugin-ების ჩართვა/გამორთვა და პარამეტრები ემთხვევა, გარდა ქვემოთ ჩამოთვლილისა
(ე.ი. DS/BC/Golden/TvT განრიგი, Castle Siege server 0, /pkclear და ა.შ. = კოდი).
- [x] EXP 100, jewel 2%, excellent 1%, Loch 5%, quest item 50%, ring/pendant
      0.5% / exc 0.02%, Guardian 0.2% — ემთხვევა
- [x] VIP სერვერი 1.5 (150x) — donate გვერდზე (en/ru) სწორად წერია
- [x] /offlevel: live-ში მნიშვნელობა არ ინახება → კოდის default 9 / 24 სთ მოქმედებს
2026-12-01: სრული შედარება (ყველა config ცხრილი + NPC მაღაზიები) აჩვენა, რომ
სხვაობა ბევრად მეტი იყო. **კოდი live-ს დაემთხვა** (live = სწორი), ახალი
ინსტალაცია შემოწმდა ნამდვილ Postgres-ზე:
- [x] ზენი 100 (იყო 500)
- [x] Box of Heaven 2% (იყო 1%)
- [x] Box of Kundun +1…+5: ნივთი 100%-ით, ზენი აღარ ვარდება (იყო 20%, მერე 90%)
- [x] Zaikan და Death Beam Knight: 2 silver medal, 5 drop (იყო 1 / 4)
- [x] PvP spot-ები: 21, ბოსების ზონებით (იყო 16); Hell Maine Arena-ში 10/7-ზე
- [x] DS/BC ბილეთების ნაწილები (Blood Bone, Devil's Eye/Key) არ ვარდება
- [x] jewel drop-ში აღარ არის Town Portal Scroll და Jewel of Creation;
      Jewel of Creation-ის jewel mix ამოღებულია (2026-12-08: mix დაბრუნდა,
      `ClassicJewelBundlesUpdatePlugIn`)
- [x] მშვილდებს/არბალეტებს ისარი არ სჭირდება (ammo consumption 0)
- [x] Arena-ს spawn gate 61-65/114-116 (იყო 101-103/115-117)
- [x] 2 game server (`Database:GameServers` = 2), server 1 = VIP (Is VIP ≥ 1, EXP 1.5)
- [x] საიტის guide (en/ru): Zaikan/DBK 2 medal
- [ ] **შეგნებულად კოდში არ გადავიდა** (live-ის ბაზაში და backup-ებშია):
      monster spawn-ები (live: მაგ. Atlans 48 spawn 371-ის ნაცვლად, 1 Balrog,
      2 Hydra) და 12 NPC მაღაზიის მარაგი (Caren-ის Kundun box-ები live-ში აღარ იყიდება)
- [x] დარჩენილი სხვაობები ქცევას არ ცვლის: live-ის ნარჩენები (Gold Medals,
      TvT Points ატრიბუტები, 2 უცნობი plugin, წაშლილი "self-only buffs" update),
      live-ში შეუნახავი მნიშვნელობები, რომლებიც default-ს უდრის (/offlevel 9/24 სთ,
      PvP min victim level 50), Box of Heaven-ის გამოუყენებელი ItemLevel 10
- [x] **ლოკალური ბაზა = live** (15:40-ის dump): `openmu-db-arena-local` (15440) და
      `openmu-db` (5440), ერთი volume `openmu-local-live`, Postgres 18. ძველი
      კონტეინერები შენახულია: `openmu-db-before-live-sync`,
      `openmu-db-arena-local-before-live-sync`

### უსაფრთხოება
- [x] Postgres-ის პორტი გარედან არ ჩანს; ადმინკა მხოლოდ `127.0.0.1:8080`;
      გახსნილია მხოლოდ თამაშის პორტები და საიტი (8081 → Cloudflare)
- [ ] ⚠️ role-ების (`config`, `account`, `friend`, `guild`) პაროლები live-ზეც
      default-ია (= სახელი). ბაზა გარედან მიუწვდომელია, ამიტომ რისკი დაბალია;
      admin-ის (`DB_ADMIN_PW`) პაროლი `.env`-შია, არ შემიმოწმებია

## 3. თამაში 👤

შედეგი 2026-12-01 (Claude, ლოკალურად live-ის ასლზე `openmu-db-arena-local`,
Debug build = live-ის კოდი, კლიენტი computer use-ით, ორი/სამი კლიენტი ერთ IP-ზე).
ტესტის ანგარიშები (`tpgm` GM, `tpuser`, `tpvip`, `tpvipold`, `tpthird`) მხოლოდ
ლოკალურ ბაზაშია, პაროლები `Desktop\OldMu\test-accounts.txt`-ში. level/ზენი/PK
ტესტისთვის SQL-ით მიეცა (offline-ზე). **შეზღუდვა:** კლიენტი synthetic მაუსით
ნივთს ვერ იღებს (drag არ მუშაობს), ამიტომ trade, mix, საწყობი, Magic Backpack,
`/exchange` და drop-ის აღება შენზე რჩება. ⚠️ = ნაპოვნი ბაგი / შენიშვნა.
იმავე დღეს შენ შეამოწმე კლიენტით: მონიშნული `[x] … 👤` და სათაურში "👤, მთლიანად
მუშაობს".

### 3.1 Launcher და შესვლა
- [ ] **სუფთა კომპიუტერზე:** MEGA-დან გადმოწერა → launcher → update feed-ის
      სინქრონიზაცია → Main.exe უერთდება `play.evote.ge`-ს.
      2026-12-02, Claude (ამავე კომპიუტერზე, ცარიელ საქაღალდეში): `dist\OldMu.zip`
      ამოიხსნა, ერთი ფაილი (`legacy/main_frame.rcss`) ძველ ვერსიად შეიცვალა →
      launcher: "Updated 1 files. Ready to play.", Status Online; ფაილი feed-ის
      ვერსიაა (93829597…); START GAME → `Main.exe connect /u188.129.223.243 /p44406`
      → live-ის სია "Goddard" / "Goddard - VIP" ✅. დარჩა 👤: MEGA-დან გადმოწერა და
      ნამდვილად სხვა კომპიუტერი (runtime-ები, დრაივერები)
- [x] სერვერების სია: "Goddard" და "Goddard - VIP", PvP-ის გაფრთხილების გარეშე
- [x] ჩვეულებრივი ანგარიში VIP სერვერზე ვერ შედის (ლოგი: "doesn't fulfill the join
      requirement Is VIP: 1"); VIP ანგარიში შედის. ⚠️ კლიენტი უარზე წერს
      **"No charge info"** — მოთამაშისთვის გაუგებარია (კლიენტის ფიქსირებული ტექსტი)
- [x] VIP სერვერზე მართლა VIP სერვერზე ხვდები: კლიენტი 45904-ს უერთდება (server 1).
      ლოკალური ტესტი router-ს არ ამოწმებს — live-ზე ცალკე (ნაწილი 6)
- [x] VIP-ის ვადის გასვლის შემდეგ VIP სერვერზე შესვლა უარყოფილია
      ("Your individual subscription term is over")

### 3.2 პერსონაჟი
- [x] შექმნის ფანჯარაში მხოლოდ Dark Wizard, Dark Knight, Elf, Magic Gladiator;
      DL / Summoner / RF არ ჩანს. ოთხივე შეიქმნა (DK, DW, Elf, MG)
- [x] HUD-ზე "MU Item Shop (X)" ღილაკი აღარ ჩანს. legacy თემაში ჩანდა (modern /
      classic უკვე მალავდა), `X` → "Cannot open MU Item Shop". გასწორდა
      `themes/legacy/main_frame.rcss`-ით (ღილაკი დამალულია, დანარჩენი 4 და PvP ღილაკი
      ერთი ადგილით მარცხნივ), შემოწმდა თამაშში; გამოქვეყნდა 2026-12-01 update feed-ში
      და `OldMu.zip`-ში. ⚠️ `X` ისევ აჩვენებს შეცდომას (საჭიროებს `Main.exe`-ს build-ს);
      MEGA-ზე ხელახლა ატვირთვა — 👤
- [x] ახალ პერსონაჟს inventory-ს დამატებითი რიგები **დახურული** აქვს (`K`: 1st–4th
      დაკეტილია, ბაზაში `InventoryExtensions` = 0)
- [x] master skill tree-ს ღილაკი არ ჩანს (Character info: Close / Quest / Pet),
      `A` არაფერს ხსნის
- [x] გასვლა/შესვლა და სერვერის გადართვა (server 1 → 0): პოზიცია (146,144), level,
      სტატები, ნივთები და ზენი (warp-ის 2000/8000 ზენი ჩამოჭრილი) შენახულია.
      ნივთის გადატანა და მერე შენახვა — 👤

### 3.3 Level, სტატები, reset, party
- [ ] EXP 100x (VIP სერვერზე 150x) — 1→100, 100→200 რამდენ ხანში.
      `/resetinfo`: server 0 = x100, VIP 5 reset-ით = x120 (150 × 0.8) ✅. Claude, offline
      leveling 10 წთ, ორი ერთნაირი DK (STR/VIT 1000) Lorencia-ს spider-ებთან: server 0 →
      level 36 (545,001 EXP), VIP → level 40 (731,236 EXP, ×1.34) — VIP უფრო სწრაფია ✅.
      ჩვეულებრივი აღჭურვილობით 1→100 / 100→200 დრო — 👤
- [x] `/addstr`, `/addagi`, `/addvit`, `/addene`, `/add str 100` (STR 28→138,
      point 1000→860)
- [x] `/reset` (level 400 → level 10, Resets 1, სტატები base-ზე, 500 point, ზენი 0),
      `/resetinfo`; EXP კლებულობს: 0–4 reset 1.0, 5 reset 0.8 (VIP-ზე x120)
- [x] 2nd class quest (BK / SM / ME) ბოლომდე 👤
- [x] party: ყველა ახლოს მდგომი წევრი **სრულ სოლო EXP-ს** იღებს 👤
- [x] buff-ები: Soul Barrier party-ზე, Greater Defense/Damage სხვა მოთამაშეზე,
      Swell Life მთელ party-ზე. Claude, ბოტებით (party: Elf + DW + DK, მეოთხე Elf
      party-ს გარეთ, effect-ის პაკეტებით): Greater Defense party-ს გარეთ მოთამაშეზე ✅,
      Greater Damage party-ის წევრზე ✅, Soul Barrier party-ის წევრზე ✅ და party-ს
      გარეთ — **არ** ედება ✅, Swell Life → სამივე party-ის წევრს, გარეთ მყოფს არა ✅.
      ქალაქში (safe zone) skill-ები არ მუშაობს — ჩვეულებრივი MU-ს წესი

### 3.4 რუკები
- [x] `M`-ში და `/move`-ით არ არის: Elvenland, Aida, Kanturu, Karutan, Raklion,
      Peace Swamp, Vulcanus. `M` = Arena, Lorencia, Noria, Devias 1–4, Dungeon 1–3,
      Atlans 1–3, Lost Tower 1–7, Tarkan 1–2, Icarus. `/move aida|elbeland|kanturu`
      არაფერს აკეთებს (შეტყობინების გარეშე); `/move noria|tarkan` მუშაობს
- [x] farm spot-ები ადგილზეა (Lorencia, Devias, Noria, Dungeon, Atlans,
      Lost Tower, Tarkan, Icarus, Arena) 👤
- [x] `Tab`: მთელი რუკა, ბოსები და respawn-ის ტაიმერი (Tarkan: "Zaikan / Death Beam
      Knight Alive" → მოკვლის შემდეგ "Respawn 1:59:46"). ⚠️ პატარა: Tarkan-ზე Zaikan-ის
      წარწერა ზედა ჩარჩოზე იჭრება
- [x] Arena-ში სიკვდილი → ჩვეულებრივად გაცოცხლება (ცეცხლის სვეტში ჩარჩენა აღარ არის) 👤
- [x] PvP ზონაში შესვლა/გასვლისას შეტყობინება ("You have entered / left a PvP zone")

### 3.5 Drop და ნივთები (👤, მთლიანად მუშაობს)
- [x] jewel-ები ~2%; Jewel of Guardian monster lvl 50+-დან (0.2%)
- [x] excellent: Tarkan / Icarus-ში მხოლოდ მაღალი დონის (50–69) excellent
- [x] ring / pendant იშვიათია; Box of Heaven → +7…+11 ნივთი
- [x] მიწაზე ნაჩვენები ზენი = აღებული ზენი
- [x] +12-ზე აწევა უარყოფილია (max +11)
- [x] Chaos Machine: Chaos Weapon, Wings, +10/+11, **Life Stone** (Guardian-ით)

### 3.6 ბოსები და გამოცხადებები
- [x] `/bosses`: respawn-ის დრო = `Tab` რუკა ("dead, respawns in 1h 59m 49s").
      ⚠️ **ბაგი (გასწორდა):** სიაში 3-ჯერ ეწერა "Hell Maine (Aida): alive" — Aida
      ამოღებულია, მაგრამ მისი 3 Hell Maine spawn ბაზაშია და
      `BossMapMarkersPlugIn.GetBossStatusesAsync` `IsActive`-ს არ ამოწმებდა. ახლა
      არააქტიური რუკები გამოტოვებულია (ტესტი `BossOfInactiveMapIsNotListedAsync`),
      ლოკალურად თამაშში შემოწმდა: Arena, Atlans ×2, Tarkan ×2, Icarus, Aida აღარ არის.
      live-ზე 2026-12-01 13:39 UTC-დან (image `oldmu-server:bosses-fix-83aaa1791`,
      rollback `before-bosses-fix-83aaa1791`); live-ზე `/bosses` თამაშში — 👤
- [x] Hydra, Balrog, Zaikan, Death Beam Knight, Dark Phoenix: გარანტირებული
      Kundun box + silver medal 👤
- [x] "X killed Boss!" ჩანს **ორივე** სერვერზე (GM server 0-ზე `/killall` Tarkan-ში →
      "TpGmElf killed Zaikan! / Death Beam Knight!" VIP სერვერის კლიენტშიც)
- [x] Kundun +5-ის გახსნისას გამოცხადება ნივთით 👤

### 3.7 ივენთები (👤, მთლიანად მუშაობს)
- [x] გამოცხადება 5 და 2 წუთით ადრე; შესვლა 5 წუთი
- [x] `/joinds`, `/joinbc` სოლოდ და party-ით (leader შეჰყავს ყველას)
- [x] tier level-ით (reset-ები არ ითვლება), party-ში უმცირესი level
- [x] დღეში ერთხელ თითო ივენთზე თითო პერსონაჟი
- [x] ერთი IP-დან ერთი ანგარიში ერთ ივენთში (ორივე სერვერის ჯამში)
- [x] მონსტრების რაოდენობა/HP და ჯილდო party-ის ზომით
- [x] silver medal ჩანთაში; სავსე ჩანთისას ატრიბუტში
- [x] Golden Invasion 23:00; TvT `/jointvt` 23:30 Arena — MVP 3, გუნდი 1 medal

### 3.8 NPC-ები, ვაჭრობა, Magic Backpack (👤, მთლიანად მუშაობს)
- [x] Thompson: Kundun +3 = 5, +4 = 10 silver; Magic Backpack = 30 silver (2026-12-17: 50 → 30)
- [x] Magic Backpack: მარჯვენა კლიკი = +1 რიგი, max 4; ჩანს პერსონაჟის
      ხელახლა არჩევის შემდეგ; `K` ხსნის
- [x] Caren-ის ზენით Kundun box-ები ამოღებულია
- [x] `/exchange`: 3 ნივთი, tier-ები, მაღალი ნივთი დაბალ target-ზე მიდის, პირიქით არა
- [x] trade, personal store, warehouse
- [ ] Lahap Lorencia-ში, შადრევნის აღმოსავლეთით (144, 127) ჩანს და ფანჯარა იხსნება;
      Bless, Soul, Chaos, Creation → 10/20/30 შეკვრა (500k zen ყოველ 10-ზე)
      და დაშლა (1kk zen) მუშაობს
- [ ] Lahap ბანკთან (Safety Guardian) დგას Devias-ში, ქალაქიდან გასასვლელთან (221, 63;
      ქალაქის ჩრდილოეთში (193, 13) აღარ დგას) და Noria-ში (175, 96)
- [ ] Lost Tower 1-ში (201-207, 76), Atlans-ში (20-26, 17) და Tarkan-ში (192-198, 72) warp-ის ადგილას დგანან ბანკი
      (Safety Guardian), Potion Girl Amy (მაღაზია) და Lahap; სამივეს ფანჯარა იხსნება

### 3.9 PvP (👤 + Claude, მთლიანად მუშაობს)
- [x] HUD-ის PvP ღილაკი: ჩართვა/გამორთვა, party/guild წევრებს არ ურტყამს Ctrl-ის გარეშე
      ("PvP mode ON: a click attacks players" / "OFF: hold Ctrl")
- [x] `/zones`, კვლა spot-ზე → prestige; duel-ის მოგება → prestige
- [x] `/ranking` ("PvP ranking of this week: 1. nina 60 prestige"), `/ranking all`
      ("PvP legends (all weeks): 1. nina 60 prestige, K 5 / D 1")
- [x] PK სტატუსი ("Outlaw Warning"); `/pkclear` 1,999,999,999 ზენით → "You don't have
      enough Money"; 2,100,000,000 → 100,000,000 (ზუსტად 2B), "Commoner"; PK-ის
      გარეშე → "You are not a Player Killer"

### 3.10 MU Helper და /offlevel (👤, მთლიანად მუშაობს)
- [x] DK helper არ დადის კურსორისკენ; Swell Life-ის დროს არ მიდის კედლისკენ
- [x] Elf მშვილდით helper-ის დროს არ ტრიალებს კურსორისკენ
- [x] `/offlevel`: ჩვეულებრივი 9 სთ, VIP 24 სთ შემდეგ ჩერდება
- [x] offline სესია ჩერდება სიკვდილზე / ზენის დამთავრებაზე, მოთამაშე ქრება სიიდან
- [x] იმავე სერვერზე შესვლა offline სესიას იღებს; მეორე სერვერზე — "already connected"

### 3.11 Castle Siege
- [x] siege მხოლოდ server 0-ზე; server 1-ზე siege NPC-ები არაფერს აკეთებენ. Claude,
      ბოტით Valley of Loren-ის Guard-თან (220): server 0 → siege-ის პაკეტი (`B9 03`),
      server 1 → მხოლოდ "Talking to this NPC (220, Guard) is not implemented yet."
      ⚠️ ტექსტი მოთამაშისთვის უხეშია (VIP სერვერზე ჩანს)
- [x] ლოკალურად (მოთხოვნები შემცირებული): რეგისტრაცია → marks → ბრძოლა →
      crown → ჯილდო; Valley of Loren Crywolf-ით + gate 123. Claude, ბოტებით
      (2026-12-02; ბაზაში მოკლე განრიგი, RegisterMinMembers 3, ჯილდოსთვის 60 წმ):
      ფაზები თავისით: RegisterGuild → Idle2 → RegisterMark → Idle3 → Notify → Ready →
      Start → End → EndCycle → ადრეული RegisterGuild ✅; გილდია TpSiege (master lvl 400)
      დარეგისტრირდა ✅; Sign of Lord +3 ნიშნები 1…5 ✅, არასწორ ფაზაში უარი და ნივთი
      რჩება ✅; Notify-ზე გილდია შეირჩა, ბოტებს თავდამსხმელის effect ✅; Start-ში
      ორი switch + გვირგვინთან დგომა → 90 წმ-ში მფლობელი TpSiege, End-ის შემდეგ
      `OwnerGuildId` = TpSiege, `IsOccupied` ✅; მონაწილეებს თითო ბრძოლაზე 5 × Box of
      Kundun +4 ✅. gate 123: Crywolf (239,42) → Valley of Loren (157,39) ✅.
      **არ შემოწმდა:** ჭიშკრის / statue-ების დანგრევა და ციხეში სიარული (ბოტები
      Start-ის შემდეგ პირდაპირ switch-ებთან შევიდნენ), დამცველი გილდია — 👤
      შენიშვნა: switch-ების ზუსტი ადგილი siege-ის NPC-კონფიგურაციაშია (Switch1
      167,194), spawn-ის ცხრილში სხვა წერია (167,195)

### 3.12 დაცვა და დუპი (მხოლოდ ლოკალურად)
2026-12-01, Claude: სკრიპტით მართული სატესტო კლიენტით (scratch, რეპოში არ არის;
`src/Network/LoginProbe`-ის მსგავსად სერვერის Network ბიბლიოთეკით ლაპარაკობს).
"კლიენტის მოკვლა" = კავშირის მკვეთრი გაწყვეტა (TCP RST) მოქმედების გაგზავნიდან
0–20 ms-ში. ყოველი ცდის შემდეგ ბაზაში ნივთები და ზენი შემოწმდა.
- [x] ერთი IP-დან მე-3 ანგარიში ვერ შედის (ორივე სერვერის ჯამში: server 1 + server 0
      → მე-3 უარი, ლოგი "exceeded the maximum connection limit of 2"). ⚠️ კლიენტი
      წერს **"The server is full"**. /offlevel-იც ითვლება: offline სესია + 1 ანგარიში
      → მე-3 `ServerIsFull`
- [x] კლიენტის მოკვლა trade-ის / mix-ის / NPC-სთან გაყიდვის დროს: ნივთი არ ორმაგდება
      და არ იკარგება
      - NPC-სთან გაყიდვა (Jewel of Bless → Hanzo), გაწყვეტა 0/0/1/5/20/0 ms: ყოველ ჯერზე
        −1 ნივთი, +3,000,000 ზენი
      - Chaos Machine: ნივთი ჩადებული, mix-ის გარეშე გაწყვეტა → ნივთი inventory-ში
        დაბრუნდა (ლოგი "Returned 1 items from temporary storage"); Potion of Bless mix
        + გაწყვეტა 0/0/1/5/20 ms → ყოველ ჯერზე −1 jewel, +10 potion, −100,000 ზენი
      - trade (A→B Jewel of Bless, ზოგჯერ B→A 5,000,000 ზენი), 9 ცდა: გაწყვეტა ნივთის
        ჩადების შემდეგ / ერთი accept-ის შემდეგ / ორივე accept-ის შემდეგ, A-ს ან B-ს
        მხრიდან, 0–20 ms → jewel-ების ჯამი ყოველთვის 10, ზენის ჯამი 200,000,000;
        accept-მდე trade უქმდება, ორივეს accept-ის შემდეგ სრულდება
- [x] `/offlevel` + შესვლა იმავე/მეორე სერვერზე: ნივთები არ ორმაგდება (4 რაუნდი, ზოგი
      მაშინვე): მეორე სერვერზე `AccountAlreadyConnected`, იმავეზე offline სესიას
      იბარებს ("has an active offline session. Stopping it and reloading account
      data"); ნივთები უცვლელია, ზენი −16,000 = helper-ის ჩართვა
- [x] სერვერის restart მოთამაშეებით: პროგრესი შენახულია. 13 ონლაინ (12 ბოტი +
      `TpVipDk`, რომელმაც 3 ნივთი გაყიდა); გაჩერებამდე ბაზაში ძველი მდგომარეობა
      (10 jewel, 100M), graceful გაჩერების (Ctrl+C ×2 / docker-ის SIGTERM) შემდეგ —
      7 jewel, 109M ("Saving all open sessions..."). პერიოდული შენახვა ჩართულია
      (1 წთ), ანუ crash-ზე მაქსიმუმ ბოლო ~1 წუთი იკარგება
- [x] 10+ კლიენტი/ბოტი ერთად, სერვერი რამდენიმე საათი: მეხსიერება არ იზრდება
      უსასრულოდ. 12 ბოტი (ცალკე loopback IP-ებიდან, ჩატი ყოველ 15 წმ-ში, `/zones`)
      3 საათი, 20:59–23:59; არცერთი არ გათიშულა, ლოგში შეცდომა/გაფრთხილება არ არის.
      Debug build, Windows, docker-ის გარეშე (working set / private, 5 წთ-ში ერთხელ):
      დასაწყისი 585 / 491 MB → პიკი 620 / 514 (21:20–21:40) → GC-ის შემდეგ ~507 / 398
      (22:00–23:00) → 573 / 465 (23:00–23:30, Golden Invasion-ის დრო) → ბოლოს
      522 / 414 MB. handles 930–1140 მერყეობს, threads 34–38 — ზრდის ტენდენცია
      არ არის. live `docker stats` 2026-12-01 20:12–23:13 UTC (deploy-დან 6.5–9.5 სთ,
      0–1 მოთამაშე, 10 წთ-ში ერთხელ): oldmu-server 911–920 MiB სტაბილურად, 23:03-ზე
      ერთჯერადი 1.03 GiB (ბაზაც 279 MiB — სავარაუდოდ ერთდროული DB აქტივობა), 10 წთ-ში
      უკან 947 MiB; PIDs 22–25 ✅. დატვირთვით (ბევრი მოთამაშე) live-ზე — 👤

## 4. საიტი (oldmu.evote.ge) 👤 / 🤖

შედეგი 2026-12-02 (Claude). live-ზე მხოლოდ კითხვა (GET, ბრაუზერი, ტელეფონის სიგანე
375 px); რეგისტრაცია, donations და admin — **ლოკალურად**: live-ის ასლი
(`openmu-db-arena-local`) + Debug სერვერი + საიტი `dotnet run`-ით, ცალკე data
საქაღალდით და ცალკე API key-ით (`Registration,CashShop`). ტესტის შემდეგ ყველაფერი
აღდგა: სატესტო ანგარიშები და key წაშლილია, `ratarata`-ს პაროლი, VIP ვადა (7 დეკ.) და
`ffff`-ის inventory (0) — ძველ მნიშვნელობებზეა. შენიშვნა: ნაწილი 3-ის ანგარიშები
(`tpgm` …) ლოკალურ ბაზაში აღარ არის.
**live-ზე გასწორდა 2026-12-02 ~17:50 UTC** (website image `oldmu-website:https-redirect`
= latest; rollback `oldmu-website:before-website-https-redirect`, `~/openmu/website-before-
website-https-redirect.tgz`, `website-data-before-website-https-redirect.tgz`; donation
settings-ის ასლი `~/openmu/donation-settings-before-backpack-name.json`).

### 4.1 გვერდები (en + ru)
- [x] index, register, ranking, guide, exchange, donate (+ admin) — 200, en და ru;
      ყველა შიდა ბმული ენას ინარჩუნებს, ენას მხოლოდ გადამრთველი ცვლის
- [x] ტელეფონის სიგანეზე (375 px) არაფერი გადადის ეკრანს გარეთ — 12-დან 11 გვერდი
      წესრიგში იყო. ⚠️ **ბაგი (გასწორდა):** `ru/guide.html`-ის ბოსების ცხრილი 456 px
      იყო (გრძელი სიტყვები "Возрождение", "серебряных"), გვერდი გაგანიერდა და ☰ მენიუს
      ღილაკი და "EN" ეკრანს გარეთ გავიდა. გასწორდა soft hyphen-ებით (`&shy;`):
      ტელეფონზე სიტყვა დეფისით იყოფა, desktop-ზე არაფერი იცვლება. live-ზეა
- [x] Download → MEGA ბმული (`DOWNLOAD_URL`), Discord ბმული ადგილზეა (en + ru);
      "No Shop" / "Нет Магазина" ადგილზეა. თვითონ MEGA/Discord გვერდები არ გამიხსნია
- [x] "N players online" = რეალური რაოდენობა: საიტი 2, სერვერის `/api/status` 2
      (`playersList` 2 სახელი)
- [x] guide-ის ციფრები (en + ru): `/pkclear` 2,000,000,000 ✅, Thompson Kundun +3 = 5 /
      +4 = 10 ✅, ბოსები და medal-ები ✅; VIP 150x და /offlevel 24 / 9 სთ donate
      გვერდზეა ✅. ივენთების დრო (DS 13:00/19:00/22:00, BC 13:30/19:30/22:30, Golden
      23:00, TvT 23:30) აქ კონფიგთან არ შემიდარებია — თამაშში ნაწილი 3.7-ში შემოწმდა

### 4.2 რეგისტრაცია 🤖
- [x] სწორი რეგისტრაცია → ამ ანგარიშით თამაშში შესვლა: საიტით შექმნილი `tpweb2` →
      `LoginProbe` → "Okay", არასწორი პაროლით → "InvalidPassword". შენიშვნა: `LoginProbe`
      პაროლის მხოლოდ 10 byte-ს აგზავნის, ამიტომ 10+ სიმბოლოს პაროლი მასთან ყოველთვის
      ვარდება — ეს საიტის ბაგი არ არის (ჰეში სერვერის BCrypt-ით შემოწმდა: სწორია)
- [x] დაკავებული login (`negroid`) → 409 "already taken"; login `ab` / კირილიცა,
      მოკლე პაროლი, განსხვავებული პაროლები, პაროლი = login → 400 და სწორი ველი
- [x] proof of work 21 bit (Python-ში 1.9 წმ); 3 წამზე ადრე → "That was too fast";
      არასწორი nonce → "security check failed"
- [x] ერთ IP-ზე: 3 ანგარიში ზედიზედ იქმნება, მე-4 → 429 "3 accounts in a row. Try again in
      10 min"; 10 წუთის მერე ისევ 3. დღიური და საერთო ლიმიტი აღარ არის (2026-12-25);
      ფორმის 11-ე გაგზავნა 10 წუთში → 429
- [x] honeypot შევსებული → უარი (ლოგში "dropped by the honeypot"); challenge-ის
      მეორედ გამოყენება → "already used"
- [x] სერვერი მიუწვდომელია → რეგისტრაცია 503 "not available right now", ranking და
      exchange 503 ტექსტით, `/api/status` → online false (500 არსად)

### 4.3 რეიტინგი და exchange 🤖
- [x] 5 tab (ლოკალურად და live-ზე), ძებნა ("nin" → nina), კლასის ფილტრი (Fairy Elf →
      Muse Elf, Dark Knight → DK + BK), ცარიელ DS/BC-ზე "Nobody is ranked here yet",
      უცნობი board → 404; GM `Admin` სიაში არ ჩანს. online წერტილი — მხოლოდ "Offline"
      ვნახე (ონლაინ პერსონაჟი არ მყავდა) — 👤
- [x] reset → რეიტინგში 1 წთ 50 წმ-ში (ცვლილება SQL-ით, cache 2 წთ)
- [x] exchange.html (ლოკალურად და live-ზე): 33 სურათი, 404 არცერთი; სია
      `/api/guide/exchange`-იდან მოდის (იგივე კონფიგი, რასაც `/exchange` იყენებს): 3 tier
      (0+ / 26+ / 44+), საჭიროა 3 ნივთი

### 4.4 Donations
- [x] გადახდის მეთოდი არ არის (ცარიელი IBAN) → "Donations are not open yet"
- [x] შეკვეთა: არარსებული პერსონაჟი → უარი (სახელი case-sensitive-ია: `FFFF` ≠ `ffff`,
      ტექსტიც ასე წერს); backpack პერსონაჟზე, რომელსაც 4 რიგი აქვს → "already has the
      largest inventory"; ჩაურთველი მეთოდი → "Choose a payment method"
- [x] **BOG:** `OM-46KTG` (VIP 7, 6.5 GEL, IBAN/holder ჩანს) → confirm → offline
      პერსონაჟზე 1 წმ-ში delivered; მეორე confirm → 409. backpack, როცა ანგარიში online
      იყო: `paid` + "waiting for logout", logout-იდან ~3 წმ-ში delivered,
      `InventoryExtensions` 0 → 1
- [x] **CryptoBot (testnet):** გამოტოვდა შენი გადაწყვეტილებით (2026-12-02) —
      invoice → გადახდა → მიწოდება testnet-ით **არ შემოწმებულა**. ლოკალურად: webhook
      ხელმოწერის გარეშე / არასწორი ხელმოწერით → 401
- [x] VIP დღეები ემატება არსებულ VIP-ს: 7 დეკ. → 14 დეკ. → 21 დეკ.
- [x] სტატუსები: cancel (pending → cancelled, მერე confirm → 409); Failed → retry →
      delivered (პერსონაჟი გადავარქვი → "Account not found." → Failed, დავაბრუნე →
      retry); "delivered" მხოლოდ Uncertain-ზე (Failed/Delivered-ზე 409). Uncertain და
      expired (მხოლოდ CryptoBot) ლოკალურად ვერ მივიღე — არ შემოწმდა
- [ ] Telegram — ლოკალურად token არ არის — 👤
- [x] შეკვეთის გვერდი სხვისი ID-ით: ID 128-bit შემთხვევითია, გამოცნობილი → 404.
      ჩანს: პერსონაჟი, პაკეტი, თანხა, საბანკო რეკვიზიტები, სტატუსი; **არ ჩანს:** login,
      IP, admin-ის შენიშვნა, შეცდომა
- [x] SEPA — საიტიდან საერთოდ ამოღებულია (2026-12-03); ევროპა/ამერიკა → NOWPayments (კრიპტო)

### 4.5 საიტის ადმინი (/admin.html)
- [x] არასწორი პაროლი → 401; 6-ე მცდელობა 15 წუთში → 429 (5 / 15 წთ ერთ IP-ზე)
- [x] პაკეტები, ფასები, IBAN: შენახვა → donate options-ში მაშინვე ჩანს (bog, vip7
      6.5 GEL); IBAN ნორმალიზდება (ჰარები, დიდი ასოები); არასწორი IBAN და პაკეტი VIP +
      backpack ერთად → 400
- [x] live backpack პაკეტს ერქვა **"VIP 30 days"** (id `backpack`, 1 backpack, 1.5 USD /
      3 GEL) — ⚠️ გასწორდა: ახლა "Magic Backpack" (admin API-ით, სხვა არაფერი შეცვლილა)
- [x] logout → 200, მერე `/orders` და `/settings` → 401; cookie-ს გარეშე orders,
      settings, PUT settings, confirm → 401

### 4.6 უსაფრთხოება 🤖
- [x] live: `/data/registrations.json`, `donation-orders.json`, `donation-settings.json`,
      `/data/keys/`, `appsettings.json`, `OldMuSite.dll` → 404; `/api/admin/*` → 401
- [x] website API key (`Registration,CashShop`) ლოკალურად: ban, პაროლის შეცვლა,
      disconnect, შეტყობინების გაგზავნა → 403; cash-shop grant დაშვებულია (CashShop
      როლი); key-ის გარეშე → 401
- [x] HTTPS მუშაობს (CSP, X-Frame-Options DENY). ⚠️ `http://` https-ზე არ გადადიოდა და
      HSTS არ იყო — გასწორდა საიტში: `X-Forwarded-Proto: http` → 308 https-ზე (იგივე
      მისამართი და query), https-ზე `Strict-Transport-Security: max-age=31536000`;
      header-ის გარეშე (სერვერიდან პირდაპირ) არაფერი იცვლება. IP-ლიმიტები რეალურ IP-ს
      ითვლის: `registrations.json`-ში საჯარო IP (93.177.x.x), არა docker-ის 172.x
- [x] ახალ asset-ს deploy-მდე არ ვამოწმებთ live URL-ით (Cloudflare 404-ს ქეშავს) —
      წესი; ამ ტესტში ახალი asset არ ყოფილა

## 5. ადმინკა (SSH tunnel → localhost:8080) 👤

შედეგი 2026-12-02 (Claude). ყველაფერი **ლოკალურად**: live-ის ასლი
(`openmu-db-arena-local`) + Debug სერვერი, ადმინკა Playwright-ით (Edge, headless),
ლოკალური bootstrap admin `tpadmin` (`OPENMU_ADMIN_USER/PASSWORD`, მხოლოდ მეხსიერებაში,
ბაზაში არ ჩაიწერა). თამაშის მხარე — სკრიპტით მართული კლიენტით (3.12-ის `DupeTest`).
სატესტო ანგარიში `tpadmacc` / პერსონაჟი `TpAdmDk` ლოკალურ ბაზაში დარჩა. live-ზე
მხოლოდ გარედან (curl); SSH ამ სესიაში არ დამეშვა, ამიტომ live-ის შიგნით არაფერი
შემიმოწმებია.

### 5.1 შესვლა და დაცვა
- [x] გარედან ადმინკა არ იხსნება: `play.evote.ge:8080` → კავშირი არ არის;
      `oldmu.evote.ge:8080` / `:8443` (Cloudflare-ის პორტები) → მხოლოდ საიტი, `/login` 404
- [x] შესვლის გარეშე ნებისმიერი გვერდი → `/login?ReturnUrl=…`; არასწორი პაროლი და
      უცნობი login → ერთი და იგივე "The login name or password is wrong." (ლოგში
      ჩაიწერა); logout → cookie იშლება, `/accounts` → login; `account/security` იხსნება
      (2FA ჯერ არ არის ჩართული)
- [x] `users`: ახალი Viewer `tpviewer` შეიქმნა → შედის; `/users`, `/setup`, `/api-keys`,
      `/control-center` → "Access denied", `/accounts` — მხოლოდ ნახვა; წაშლის შემდეგ ვეღარ
      შედის. ⚠️ წაშლა **დადასტურების გარეშე** ხდება; ფორმაში პაროლი ღიად ჩანს
      (`type=text`); admin user-ის შექმნა/წაშლა `audit`-ში არ ჩანს
- [x] ⚠️ **live-ის admin `devadmin`** (Administrator, 2FA გამორთული) ისევ **dev პაროლით**
      შედის (`website/OldMuSite/data/dev-credentials.txt`). ადმინკა მხოლოდ
      `127.0.0.1:8080`-ზეა, ამიტომ რისკი დაბალია, მაგრამ პაროლი შესაცვლელია და 2FA
      ჩასართავი — 👤
- [x] ⚠️ `setup` **ბაზის გადაწერა შეუძლია**: Administrator-ს აქვს "Re-install" (JS confirm
      "All the current data is getting deleted…"; Cancel-ზე არაფერი ხდება — შემოწმდა) და
      snapshot / JSON backup-ის აღდგენა. დაცვა = მხოლოდ Administrator როლი + confirm.
      live-ზე ამ გვერდზე არაფერს ვაჭერთ

### 5.2 Control Center
- [x] სერვერების სტატუსი (Server 0/1, 2 Connect Server Started, Discord Bot Stopped),
      ონლაინ რაოდენობა (bot-ით 0 → 1); მნიშვნელობები = live (EXP 100, zen 100, server 1 ×1.5)
- [x] EXP rate მოქმედებს ონლაინ (offline-leveling) პერსონაჟზე re-login-ის გარეშე.
      `TpAdmDk` (level 30, STR/VIT 1000, Lorencia spider-ები), ყოველ ჯერზე იგივე საწყისი
      მდგომარეობა, 4 წთ `/offlevel`: ×100 → **+208,029** EXP (level 30); 60 წმ-ზე
      ×100 → ×1000 → **+1,229,755** (level 30→47, ×5.9). ზენის rate ლაივზე — 2026-11-30-ის
      ფიქსი (94c96adf0), აქ ხელახლა არ შემიმოწმებია
- [x] ⚠️ **per-server EXP ცვლილება restart-მდე არ მოქმედებს**: server 0 ×1 → ×10 სესიის
      შუაში → +215,664, სესიამდე → +212,121 (= ×1). მნიშვნელობა `GameServerDefinition`-შია,
      რომელსაც game server მხოლოდ start-ზე კითხულობს, Control Center კი წერს "The changes
      apply to the running game servers". live-ის VIP ×1.5 მუშაობს (3.3)
- [x] feature plugin (Stat Reset Feature) Activate → გვერდის განახლება → Active →
      სერვერის restart → Active → Deactivate (დაბრუნდა)
- [x] 🔴 **ბაგი: server 0-ის რედაქტირების შემდეგ სერვერი აღარ ირთვება.** restart-ზე
      `InvalidOperationException: There is no current configuration`
      (`GameServerDefinitionRepository.LoadDependentDataAsync`). მიზეზი: ჯერ join
      requirement-ები იტვირთება (server 1-ის "Is VIP ≥ 1" → AttributeDefinition config
      cache-დან) და მხოლოდ მერე ხდება context-ის current game configuration. ეს მუშაობს,
      სანამ ბაზა server 0-ს პირველს აბრუნებს; Control Center-ში server 0-ის EXP-ის
      შენახვამ Postgres-ში მისი row ბოლოში გადაიტანა → server 1 პირველი → crash
      (ორჯერ განმეორდა). ლოკალურად გამოსწორდა server 1-ის no-op update-ით (row ისევ
      ბოლოშია) → სერვერი ჩაირთო. **live-ზეც ასე მოხდება**, თუ server 0-ის ჩანაწერი
      შეიცვლება (მაგ. Control Center-ში მისი EXP) და მერე restart იქნება — live deploy-მდე
      server 0-ს ნუ შეცვლი.
      ✅ **გამოსწორდა კოდში** (live-ზე 3cfe9fb21-ით, 2026-12-02): configuration ახლა collection-ებზე ადრე
      იტვირთება. ტესტი `GameServerDefinitionLoadingEfCoreTests` (Explicit, Postgres):
      ფიქსით გადის, ფიქსის გარეშე იგივე შეცდომით ვარდება. ლოკალურად server 1 პირველი
      რიგით → სერვერი ჩაირთო, server 1-ს "Is VIP ≥ 1" აქვს
- [x] ⚠️ ცალკე ნაპოვნი: ვადაგასული VIP ლოკალურ PC-ზე კიდევ 4 საათი მოქმედებს — ჩატვირთული
      `ValidUntil` არის `Kind=Local` (+04), `IsValidAt` კი UTC-ს ადარებს (tpadmacc: ვადა
      18:08 UTC, 19:31 UTC-ზე `IsValidAt=True` → შევიდა VIP server 1-ზე). live Docker UTC-შია,
      იქ ეს არ ჩანს. ძველი პრობლემაა, ამ ფიქსთან კავშირი არ აქვს.
      მიზეზი: ანგარიში JSON-ით იტვირთება, Postgres `timestamptz`-ს session-ის offset-ით
      აბრუნებს (`…+04:00`), System.Text.Json კი მას `Local`-ად კითხულობს. იგივე მიზეზია
      5.3-ის "VIP until <ახლანდელი დრო>"-ისაც (დასრულებული grant კიდევ 4 სთ "ვალიდურია").
      ✅ **გამოსწორდა კოდში** (live 2026-12-03 14:44 UTC): `TimestampAsUtcJsonConverter` offset-იან
      timestamp-ს UTC-ად კითხულობს (როგორც Npgsql); ტესტი `TimestampAsUtcJsonConverterTests`.
      ლოკალურ ბაზაზე ჯერ არ შემოწმებულა (Docker გამორთული იყო) — 👤/🤖

### 5.3 ანგარიშები
- [x] ძებნა ("rato" → ratorato), ★ VIP badge (tooltip "VIP until 12/7/2026 …"),
      "VIP only" = ratarata, ratarata1 (2 ანგარიში, = ნაწილი 2)
- [x] ანგარიშის შექმნა (`tpadmacc`, Create Account ფორმა) → bot-ით პერსონაჟის შექმნა და
      თამაშში შესვლა "Okay"; `audit`-ში `accounts_create`
- [x] ban (Edit → Status Banned) → შემდეგი შესვლა `AccountBlocked`, ban logout-ის შემდეგაც
      ინახება; unban (Normal) → შედის. ⚠️ UI-ში ban ონლაინ მოთამაშეს **არ აგდებს** — ის
      თამაშს აგრძელებს logout-მდე; ამიტომ: ban, მერე `logged-in` → Disconnect.
      (ონლაინ ban-ი, რომელიც აგდებს, მხოლოდ MCP/API-შია: `players_ban`.) ban/unban
      `audit`-ში **არ ჩანს** (ზოგადი რედაქტორით ხდება)
- [x] VIP გვერდი: მიზეზის გარეშე → "The Reason field is required." / "An audit reason …
      is required."; +3 დღე → 5 დეკ., +7 → 12 დეკ. (ემატება); "End VIP" → დასრულდა;
      ონლაინ ანგარიშზე → უარი ("The account is online. Use players_disconnect first …" —
      ტექსტი MCP-ის სახელებს იყენებს); ყველაფერი `audit`-შია (Succeeded / Failed).
      ⚠️ პატარა: დასრულების შემდეგ წერია "VIP until <ახლანდელი დრო>" და არა "Not a VIP"
- [x] `logged-in`: bot-ის ანგარიში ჩანს (პერსონაჟი, server 0); Disconnect → bot-მა მიიღო
      "You got disconnected by an administrator.", `audit`-ში `players_set_offline`
- [x] 🔴 **ბაგი: "Off-level Players" → Stop არაფერს აკეთებს** (შეცდომის გარეშე, სესია
      სიაში რჩება და გრძელდება). `OfflineAccountService.StopOfflinePlayerAsync` სერვერს
      Id-ით ეძებს `IGameServer`-ის ფილტრის გარეშე და Id 0-ზე chat server-ს პოულობს.
      დროებით (live deploy-მდე): ამ ანგარიშით შესვლა იმავე სერვერზე აჩერებს სესიას.
      ✅ **გამოსწორდა კოდში** (live 2026-12-03 14:44 UTC): მხოლოდ `IGameServer`-ებში ეძებს; ტესტი
      `OfflineAccountServiceTests`; ლოკალურად Stop-მა სესია სიიდან მოხსნა

### 5.4 დანარჩენი გვერდები (ნახვა; ცვლილება მხოლოდ ლოკალურად)
- [x] `api-keys`: Viewer key შეიქმნა (სრული key ერთხელ ჩანს) → GET 200, ანგარიშის შექმნა
      403; წაშლა (დადასტურებით) → იმავე წამს 401. ⚠️ **live-ის ბაზაში აქტიურია dev key**
      `omu_wurj8DX9…` (Registration), რომლის სრული მნიშვნელობა `dev-credentials.txt`-შია —
      ლოკალურ ასლზე 200 დააბრუნა. live API გარედან მიუწვდომელია, მაგრამ ეს key
      წასაშლელია (live საიტი `omu_66a543e8…`-ს იყენებს) — 👤
- [x] `audit` (VIP, create, disconnect, website-ის donation-ები; Failed-ზე შეცდომის ტექსტი
      არ ინახება), `logfiles`, `logging-configuration` — იხსნება
- [x] `castle-siege`, `guilds`, `leaderboards`, `servers` — იხსნება
- [x] `config-updates`: "No configuration data update available."
- [x] `plugins`, `edit-item-drops`, merchants, `chat-commands`, `content-activation`,
      cash shop, account links, dashboard — იხსნება
- [x] map / terrain editor, `network-analyzer`, `discord` — ლოკალურად იხსნება (არაფერი
      შეცვლილა). 21-ვე გვერდზე: Blazor-ის შეცდომის ზოლი და console error არ არის
- [x] ორი tab: Control Center A-ში Party Size 5 → 6, ძველ B-ში Drop duration 50 → 51 →
      ახალ tab-ში 6 და 51 (B-მ A-ს ცვლილება არ დააბრუნა; ინახება მხოლოდ შეცვლილი ველი,
      preview-თი). დაბრუნდა 5 / 50. ზოგადი რედაქტორი (`edit-config`) ასე არ შემიმოწმებია

## 6. ყოველი deploy-ის შემდეგ (live smoke, ~10 წთ) 🤖 + 👤

პირველი გავლა: deploy `vip-utc-7d8c91e7a` (2026-12-03 14:44 UTC, Claude) — VIP-ის
დროის ზონის ფიქსი (`Persistence.EntityFramework.dll`) და off-level Stop-ის ფიქსი
(`Web.Shared.dll`, live-ზე 30 ნოემბრის ვერსია იყო). image `oldmu-server:vip-utc-7d8c91e7a`
= latest, rollback `oldmu-server:before-vip-utc-7d8c91e7a`.

- [x] deploy-მდე: `pg_dump` → `~/openmu/before-vip-utc-7d8c91e7a.dump` (1.56 MB),
      rollback tag, ონლაინ 2 მოთამაშე (restart-მა ~1 წთ-ით გააგდო)
- [x] `/api/status` → online; ლოგში Game Server 0 და 1 initialized, connect server-ში
      ორივე დარეგისტრირდა; restart-იდან რამდენიმე წუთში 1 მოთამაშე ისევ შემოვიდა
      (ანგარიში ახალი კოდით ჩაიტვირთა)
- [x] სერვერის ლოგი: 0 Error/Exception. ერთადერთი ხაზი `libgssapi_krb5.so.2` (.NET-ის
      native ბიბლიოთეკა, კოდის ცვლილებასთან კავშირი არ აქვს); ახალი mandatory update არ იყო
- [ ] შესვლა ორივე სერვერზე, ერთი monster-ის მოკვლა, გასვლა — 👤
- [x] საიტი: index, ranking, donate, guide, ru → 200; donate options (cryptoBot,
      nowPayments, bog) და register challenge → 200
- [x] ადმინკა იხსნება (`127.0.0.1:8080/login` → 200); Control Center შესვლით — 👤
- [ ] შემდეგი backup ფაილი გაჩნდა — ბოლო `openmu-20261203-091525.dump`, შემდეგი 15:15 UTC-ზე
