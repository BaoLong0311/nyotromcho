// NyoTromCho - Bản port offline (GTA V PC, ScriptHookVDotNet v3) từ resource FiveM "nyo-tromcho".
// Bản tối ưu: không chặn game (không Wait/Request đồng bộ), việc nặng chạy 2 lần/giây,
// không vẽ chữ gì khi chưa tới giờ hoặc chưa lại gần chó/điểm bán.
// Cài đặt: chép NyoTromCho.dll + NyoTromCho.ini vào thư mục scripts.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;

public class NyoTromCho : Script
{
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);

    // ---------- CẤU HÌNH ----------
    Vector3 zoneCenter;
    float zoneRadius;
    string[] dogModels;
    int maxSpawn, minHour, maxHour;
    bool alwaysActive;
    bool debug, showBlip, alwaysShowBlip, dogBite;
    int biteChance, biteDamage;
    float catchDistance;
    string zoneTitle;
    int zoneIcon, zoneColour, zoneAlpha, bigColour, bigAlpha;
    float zoneScale;

    bool allowBike, bikeAnyModel;
    string bikeModel;
    float bikeDistance;

    int skillSpeedMin, skillSpeedMax, skillRounds;
    bool policeEnabled, clearOnSell;
    int wantedLevel;

    string sellNpcModel, sellBlipName;
    Vector3 sellPos;
    float sellHeading, sellRadius;
    int sellIcon, sellColour, defaultPrice;
    bool sellShowBlip;
    readonly Dictionary<string, int> prices = new Dictionary<string, int>();

    // ---------- TRẠNG THÁI ----------
    readonly Random rnd = new Random();
    readonly List<Ped> dogs = new List<Ped>();
    readonly Dictionary<int, string> dogNames = new Dictionary<int, string>();
    readonly List<KeyValuePair<Ped, int>> pendingDelete = new List<KeyValuePair<Ped, int>>();
    readonly OutputArgument ox = new OutputArgument();
    readonly OutputArgument oy = new OutputArgument();
    readonly OutputArgument groundZ = new OutputArgument();

    const string CarryDict = "anim@heists@box_carry@";
    const string CarryAnim = "idle";
    const string CatchDict = "mini@repair";
    const string CatchAnim = "fixing_a_ped";
    static readonly int[] ActionControls = new int[] { 51, 38, 86 };   // các lệnh "E" của game

    Blip iconBlip, radiusBlip, sellBlip;
    Ped sellNpc;
    string pendingModelName = null;
    int nextSlow = 0;
    bool active = false, inZone = false, animsRequested = false;

    bool keyE = false, keyG = false, prevE = false, prevG = false, winKeyBroken = false;

    bool catching = false;
    bool holding = false;
    Ped currentDog = null;
    string heldModelName = null;
    int nextBark = 0;

    // skillbar
    int sbRound, sbStart, sbDuration;
    float sbPos, sbWidth;
    string sbText = "";

    public NyoTromCho()
    {
        LoadConfig();
        Tick += OnTick;
        Aborted += OnAborted;
        KeyDown += OnKeyDown;
    }

    // ===================== CONFIG =====================
    void LoadConfig()
    {
        ScriptSettings s = ScriptSettings.Load("scripts\\NyoTromCho.ini");

        zoneCenter = new Vector3(
            s.GetValue<float>("Zone", "X", -348.782f),
            s.GetValue<float>("Zone", "Y", 484.7171f),
            s.GetValue<float>("Zone", "Z", 113.34f));
        zoneRadius = s.GetValue<float>("Zone", "Radius", 200.0f);
        minHour = s.GetValue<int>("Zone", "MinHour", 18);
        maxHour = s.GetValue<int>("Zone", "MaxHour", 22);
        alwaysActive = s.GetValue<bool>("Zone", "AlwaysActive", false);

        dogModels = s.GetValue<string>("Dogs", "Models",
            "a_c_husky,a_c_poodle,a_c_pug,a_c_retriever,a_c_rottweiler,a_c_shepherd,a_c_westy")
            .Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < dogModels.Length; i++) dogModels[i] = dogModels[i].Trim();
        maxSpawn = s.GetValue<int>("Dogs", "MaxSpawn", 3);
        debug = s.GetValue<bool>("Dogs", "Debug", false);
        dogBite = s.GetValue<bool>("Dogs", "CanBite", true);
        biteChance = s.GetValue<int>("Dogs", "BiteChance", 10);
        biteDamage = s.GetValue<int>("Dogs", "BiteDamage", 10);
        catchDistance = s.GetValue<float>("Dogs", "CatchDistance", 2.5f);

        showBlip = s.GetValue<bool>("Blip", "Show", true);
        alwaysShowBlip = s.GetValue<bool>("Blip", "AlwaysShow", false);
        zoneTitle = s.GetValue<string>("Blip", "Title", "Khu Vuc Cho");
        zoneIcon = s.GetValue<int>("Blip", "Icon", 362);
        zoneScale = s.GetValue<float>("Blip", "Scale", 0.5f);
        zoneColour = s.GetValue<int>("Blip", "Colour", 7);
        zoneAlpha = s.GetValue<int>("Blip", "Alpha", 255);
        bigColour = s.GetValue<int>("Blip", "BigColour", 1);
        bigAlpha = s.GetValue<int>("Blip", "BigAlpha", 50);

        allowBike = s.GetValue<bool>("Bike", "Allow", true);
        bikeModel = s.GetValue<string>("Bike", "Model", "");
        bikeAnyModel = string.IsNullOrEmpty(bikeModel);
        bikeDistance = s.GetValue<float>("Bike", "Distance", 4.0f);

        skillSpeedMin = s.GetValue<int>("Skillbar", "SpeedMin", 2500);
        skillSpeedMax = s.GetValue<int>("Skillbar", "SpeedMax", 5000);
        skillRounds = s.GetValue<int>("Skillbar", "Rounds", 2);

        policeEnabled = s.GetValue<bool>("Police", "Enabled", true);
        wantedLevel = s.GetValue<int>("Police", "WantedLevel", 2);
        clearOnSell = s.GetValue<bool>("Police", "ClearOnSell", true);

        sellNpcModel = s.GetValue<string>("Sell", "NpcModel", "a_m_m_hillbilly_02");
        sellPos = new Vector3(
            s.GetValue<float>("Sell", "X", 188.9946f),
            s.GetValue<float>("Sell", "Y", -851.800f),
            s.GetValue<float>("Sell", "Z", 31.166f));
        sellHeading = s.GetValue<float>("Sell", "Heading", 20.07f);
        sellRadius = s.GetValue<float>("Sell", "Radius", 3.5f);
        sellBlipName = s.GetValue<string>("Sell", "BlipName", "Ban Cho");
        sellIcon = s.GetValue<int>("Sell", "Icon", 23);
        sellColour = s.GetValue<int>("Sell", "Colour", 1);
        sellShowBlip = s.GetValue<bool>("Sell", "ShowBlip", true);
        defaultPrice = s.GetValue<int>("Sell", "DefaultPrice", 100);

        foreach (string m in dogModels)
            prices[m] = s.GetValue<int>("Prices", m, 100);
    }

    // ===================== VÒNG LẶP CHÍNH =====================
    void OnTick(object sender, EventArgs e)
    {
        PollWindowsKeys();

        Ped player = Game.Player.Character;
        if (player == null || !player.Exists())
        {
            keyE = false; keyG = false;
            return;
        }

        // Việc nặng (giờ, vùng, spawn, dọn, blip) chỉ chạy 2 lần/giây
        int now = Game.GameTime;
        if (now >= nextSlow)
        {
            nextSlow = now + 500;
            SlowUpdate(player);
        }

        // Mỗi khung hình chỉ làm đúng việc cần thiết
        if (active && inZone)
        {
            if (catching) RunSkillbar(player);
            else if (!holding && dogs.Count > 0) TryCatchDog(player);
        }

        if (holding)
        {
            HandleHolding(player);
            HandleSelling(player);
        }

        if (pendingDelete.Count > 0) ProcessPendingDelete(now);

        keyE = false;
        keyG = false;
    }

    void SlowUpdate(Ped player)
    {
        active = alwaysActive || IsActiveHour();
        inZone = Dist2D(player.Position, zoneCenter) <= zoneRadius;

        if (!animsRequested)
        {
            Function.Call(Hash.REQUEST_ANIM_DICT, CarryDict);
            Function.Call(Hash.REQUEST_ANIM_DICT, CatchDict);
            animsRequested = true;
        }

        UpdateZoneBlips();
        ManageSellNpc(player);

        if (holding && (player.IsDead || player.IsCuffed))
            ReleaseDog(false);

        if (!active)
        {
            if (holding) ReleaseDog(true);
            if (catching) EndCatch();
            ClearAllDogs();
        }
        else if (!inZone)
        {
            ClearAllDogs();
        }
        else
        {
            SpawnDog(player);
            CleanupDogs();
        }

        // giữ hoạt ảnh bế chó
        if (holding && !player.IsInVehicle()
            && !Function.Call<bool>(Hash.IS_ENTITY_PLAYING_ANIM, player.Handle, CarryDict, CarryAnim, 3))
            PlayAnim(player, CarryDict, CarryAnim, 50, -1);
    }

    // Đọc giờ từ cả đồng hồ cục bộ lẫn đồng hồ mạng (khi chơi Online/phòng chủ).
    // Chỉ cần MỘT trong hai nằm trong khung giờ là chó xuất hiện.
    readonly OutputArgument clkH = new OutputArgument();
    readonly OutputArgument clkM = new OutputArgument();
    readonly OutputArgument clkS = new OutputArgument();

    bool InWindow(int hour)
    {
        return hour >= minHour && hour <= maxHour;
    }

    bool IsActiveHour()
    {
        if (InWindow(World.CurrentTimeOfDay.Hours)) return true;
        try
        {
            if (Function.Call<bool>(Hash.NETWORK_IS_GAME_IN_PROGRESS))
            {
                Function.Call(Hash.NETWORK_GET_GLOBAL_MULTIPLAYER_CLOCK, clkH, clkM, clkS);
                if (InWindow(clkH.GetResult<int>())) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    // ===================== PHÍM =====================
    void PollWindowsKeys()
    {
        if (winKeyBroken) return;
        try
        {
            bool e = (GetAsyncKeyState(0x45) & 0x8000) != 0;
            bool g = (GetAsyncKeyState(0x47) & 0x8000) != 0;
            if (e && !prevE) keyE = true;
            if (g && !prevG) keyG = true;
            prevE = e; prevG = g;
        }
        catch (Exception) { winKeyBroken = true; }
    }

    void OnKeyDown(object sender, System.Windows.Forms.KeyEventArgs e)
    {
        if (e.KeyCode == System.Windows.Forms.Keys.E) keyE = true;
        if (e.KeyCode == System.Windows.Forms.Keys.G) keyG = true;
    }

    bool ActionPressed()
    {
        if (keyE) return true;
        for (int i = 0; i < ActionControls.Length; i++)
            if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, ActionControls[i]))
                return true;
        return false;
    }

    bool ReleasePressed()
    {
        return keyG || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 47);
    }

    // ===================== BLIP =====================
    void UpdateZoneBlips()
    {
        if (showBlip)
        {
            if (active || alwaysShowBlip)
            {
                if (iconBlip == null || !iconBlip.Exists())
                {
                    iconBlip = World.CreateBlip(zoneCenter);
                    iconBlip.Sprite = (BlipSprite)zoneIcon;
                    iconBlip.Color = (BlipColor)zoneColour;
                    iconBlip.Scale = zoneScale;
                    iconBlip.Alpha = zoneAlpha;
                    iconBlip.IsShortRange = true;
                    iconBlip.Name = zoneTitle + " (" + minHour + "h-" + maxHour + "h)";

                    radiusBlip = World.CreateBlip(zoneCenter, zoneRadius);
                    radiusBlip.Color = (BlipColor)bigColour;
                    radiusBlip.Alpha = bigAlpha;
                }
            }
            else
            {
                if (iconBlip != null && iconBlip.Exists()) iconBlip.Delete();
                if (radiusBlip != null && radiusBlip.Exists()) radiusBlip.Delete();
                iconBlip = null; radiusBlip = null;
            }
        }

        if (sellShowBlip && (sellBlip == null || !sellBlip.Exists()))
        {
            sellBlip = World.CreateBlip(sellPos);
            sellBlip.Sprite = (BlipSprite)sellIcon;
            sellBlip.Color = (BlipColor)sellColour;
            sellBlip.Scale = 0.5f;
            sellBlip.IsShortRange = true;
            sellBlip.Name = sellBlipName;
        }
    }

    // ===================== SPAWN / DỌN CHÓ =====================
    void SpawnDog(Ped player)
    {
        if (dogs.Count >= maxSpawn || dogModels.Length == 0) return;

        if (pendingModelName == null)
            pendingModelName = dogModels[rnd.Next(dogModels.Length)];

        Model model = new Model(pendingModelName);
        if (!model.IsValid) { pendingModelName = null; return; }

        model.Request();                 // không chặn game: nếu chưa nạp xong thì lần sau thử lại
        if (!model.IsLoaded) return;

        // chọn điểm gần người chơi (để chắc chắn có mặt đất), nhưng vẫn nằm trong vùng chó
        Vector3 pp = player.Position;
        float x = pp.X + (float)(rnd.NextDouble() * 120.0 - 60.0);
        float y = pp.Y + (float)(rnd.NextDouble() * 120.0 - 60.0);
        float dx = x - pp.X, dy = y - pp.Y;
        if (dx * dx + dy * dy < 100f) return;   // không spawn sát người chơi
        float zx = x - zoneCenter.X, zy = y - zoneCenter.Y;
        if (zx * zx + zy * zy > zoneRadius * zoneRadius) return;

        bool ok = Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, x, y, pp.Z + 50f, groundZ, false);
        if (!ok) return;

        Ped dog = World.CreatePed(model, new Vector3(x, y, groundZ.GetResult<float>()), rnd.Next(0, 360));
        if (dog == null || !dog.Exists()) return;

        dog.IsPersistent = true;
        dog.Task.WanderAround();
        dogs.Add(dog);
        dogNames[dog.Handle] = pendingModelName;

        pendingModelName = null;
        model.MarkAsNoLongerNeeded();

        if (debug)
        {
            Blip b = dog.AddBlip();
            b.Sprite = BlipSprite.Standard;
            b.Name = "CHO";
        }
    }

    void CleanupDogs()
    {
        for (int i = dogs.Count - 1; i >= 0; i--)
        {
            Ped d = dogs[i];
            if (d == null || !d.Exists()) { dogs.RemoveAt(i); continue; }
            if (d.IsDead || d.IsInWater)
            {
                RemoveDog(d);
                dogs.RemoveAt(i);
            }
        }
    }

    void ClearAllDogs()
    {
        if (dogs.Count == 0) return;
        for (int i = dogs.Count - 1; i >= 0; i--)
        {
            Ped d = dogs[i];
            if (d != null && d.Exists()) RemoveDog(d);
        }
        dogs.Clear();
    }

    void RemoveDog(Ped d)
    {
        dogNames.Remove(d.Handle);
        d.MarkAsNoLongerNeeded();
        d.Delete();
    }

    void ProcessPendingDelete(int now)
    {
        for (int i = pendingDelete.Count - 1; i >= 0; i--)
        {
            if (now >= pendingDelete[i].Value)
            {
                Ped d = pendingDelete[i].Key;
                if (d != null && d.Exists()) RemoveDog(d);
                pendingDelete.RemoveAt(i);
            }
        }
    }

    // ===================== BẮT CHÓ =====================
    Ped GetNearbyDog(Ped player, out float bestDist)
    {
        Ped best = null;
        bestDist = 9999f;
        Vector3 pp = player.Position;
        for (int i = 0; i < dogs.Count; i++)
        {
            Ped d = dogs[i];
            if (d == null || !d.Exists() || d.IsDead) continue;
            float dist = pp.DistanceTo(d.Position);
            if (dist < bestDist) { bestDist = dist; best = d; }
        }
        return best;
    }

    void TryCatchDog(Ped player)
    {
        float dist;
        Ped dog = GetNearbyDog(player, out dist);
        if (dog == null) return;

        bool onFoot = !player.IsInVehicle();
        if (onFoot)
        {
            if (dist > catchDistance) return;
        }
        else
        {
            if (!allowBike) return;
            Vehicle veh = player.CurrentVehicle;
            if (veh == null || veh.ClassType != VehicleClass.Motorcycles) return;
            if (!bikeAnyModel && veh.Model.Hash != Game.GenerateHash(bikeModel)) return;
            if (dist > bikeDistance) return;
        }

        DrawText3D(dog.Position + new Vector3(0, 0, 0.5f), "~g~[E]~w~ - Bat Cho");
        if (ActionPressed())
        {
            catching = true;
            currentDog = dog;
            dog.IsPositionFrozen = true;
            if (onFoot)
            {
                player.IsPositionFrozen = true;
                PlayAnim(player, CatchDict, CatchAnim, 1, -1);
            }
            sbRound = 0;
            StartSkillRound(true);
        }
    }

    void StartSkillRound(bool first)
    {
        sbDuration = rnd.Next(skillSpeedMin, skillSpeedMax + 1);
        sbPos = rnd.Next(20, 71);
        sbWidth = first ? rnd.Next(10, 21) : rnd.Next(8, 13);
        sbStart = Game.GameTime;
        sbText = "Bam ~g~E~w~ khi thanh trang nam trong vung xanh (" + (sbRound + 1) + "/" + skillRounds + ")";
    }

    void RunSkillbar(Ped player)
    {
        if (currentDog == null || !currentDog.Exists()) { EndCatch(); return; }

        float cursor = (Game.GameTime - sbStart) / (float)sbDuration * 100f;

        const float cx = 0.5f, cy = 0.68f, w = 0.36f, h = 0.035f;
        Function.Call(Hash.DRAW_RECT, cx, cy, w + 0.004f, h + 0.008f, 0, 0, 0, 180);
        Function.Call(Hash.DRAW_RECT, cx, cy, w, h, 40, 40, 40, 220);
        float zoneLeft = cx - w / 2f + w * (sbPos / 100f);
        float zoneW = w * (sbWidth / 100f);
        Function.Call(Hash.DRAW_RECT, zoneLeft + zoneW / 2f, cy, zoneW, h, 80, 200, 120, 230);
        float curX = cx - w / 2f + w * (Math.Min(cursor, 100f) / 100f);
        Function.Call(Hash.DRAW_RECT, curX, cy, 0.004f, h + 0.012f, 255, 255, 255, 255);
        DrawText2D(cx, cy - 0.07f, sbText);

        if (ActionPressed())
        {
            if (cursor >= sbPos && cursor <= sbPos + sbWidth)
            {
                sbRound++;
                if (sbRound >= skillRounds) CatchSuccess(player);
                else StartSkillRound(false);
            }
            else CatchFail(player);
        }
        else if (cursor > 100f)
        {
            CatchFail(player);
        }
    }

    void CatchSuccess(Ped player)
    {
        Ped dog = currentDog;
        catching = false;
        StopAnim(player, CatchDict, CatchAnim);
        player.IsPositionFrozen = false;
        dog.IsPositionFrozen = false;

        dogs.Remove(dog);
        string name;
        heldModelName = dogNames.TryGetValue(dog.Handle, out name) ? name : null;
        dogNames.Remove(dog.Handle);

        holding = true;
        nextBark = Game.GameTime + rnd.Next(15000, 30001);
        Bark(dog);

        PlayAnim(player, CarryDict, CarryAnim, 50, -1);
        int bone = Function.Call<int>(Hash.GET_PED_BONE_INDEX, player.Handle, 28422);
        Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, dog.Handle, player.Handle, bone,
            0.01f, -0.1f, -0.1f, 50.0f, 50.0f, 50.0f, true, false, false, false, 1, true);

        if (policeEnabled)
        {
            if (Game.Player.WantedLevel < wantedLevel) Game.Player.WantedLevel = wantedLevel;
            Screen.ShowSubtitle("Da bat cho! Canh sat dang truy na ban (" + wantedLevel + " sao)", 3000);
        }
        else
        {
            Screen.ShowSubtitle("Da bat thanh cong mot con cho!", 2500);
        }
    }

    void CatchFail(Ped player)
    {
        Ped dog = currentDog;
        StopAnim(player, CatchDict, CatchAnim);
        player.IsPositionFrozen = false;
        catching = false;

        if (dog != null && dog.Exists())
        {
            dog.IsPositionFrozen = false;
            dogs.Remove(dog);

            if (dogBite && rnd.Next(1, 11) <= biteChance)
            {
                dog.Task.FightAgainst(player);
                player.Health = Math.Max(1, player.Health - biteDamage);
                Screen.ShowSubtitle("Ban da bi cho can!", 2500);
                Bark(dog);
            }
            else
            {
                Screen.ShowSubtitle("Cho da chay di!", 2500);
            }
            pendingDelete.Add(new KeyValuePair<Ped, int>(dog, Game.GameTime + 1500));
        }
        currentDog = null;
    }

    void EndCatch()
    {
        catching = false;
        Ped player = Game.Player.Character;
        player.IsPositionFrozen = false;
        StopAnim(player, CatchDict, CatchAnim);
        if (currentDog != null && currentDog.Exists()) currentDog.IsPositionFrozen = false;
        if (!holding) currentDog = null;
    }

    // ===================== ĐANG BẾ CHÓ / BÁN CHÓ =====================
    void HandleHolding(Ped player)
    {
        if (currentDog == null || !currentDog.Exists())
        {
            holding = false; currentDog = null; heldModelName = null;
            return;
        }

        int now = Game.GameTime;
        if (now >= nextBark)
        {
            Bark(currentDog);
            nextBark = now + rnd.Next(15000, 30001);
        }

        if (ReleasePressed())
            ReleaseDog(true);
    }

    void ReleaseDog(bool stopAnim)
    {
        Ped player = Game.Player.Character;
        if (currentDog != null && currentDog.Exists())
        {
            currentDog.Detach();
            currentDog.MarkAsNoLongerNeeded();
            currentDog.Task.WanderAround();
        }
        if (stopAnim) StopAnim(player, CarryDict, CarryAnim);
        currentDog = null;
        holding = false;
        heldModelName = null;
    }

    void ManageSellNpc(Ped player)
    {
        float d = player.Position.DistanceTo(sellPos);
        if (d < 150f)
        {
            if (sellNpc == null || !sellNpc.Exists())
            {
                Model m = new Model(sellNpcModel);
                if (!m.IsValid) return;
                m.Request();                   // không chặn game
                if (!m.IsLoaded) return;

                sellNpc = World.CreatePed(m, new Vector3(sellPos.X, sellPos.Y, sellPos.Z - 1f), sellHeading);
                m.MarkAsNoLongerNeeded();
                if (sellNpc != null && sellNpc.Exists())
                {
                    sellNpc.IsInvincible = true;
                    sellNpc.IsPersistent = true;
                    sellNpc.BlockPermanentEvents = true;
                    sellNpc.IsPositionFrozen = true;
                }
            }
        }
        else if (d > 250f && sellNpc != null)
        {
            if (sellNpc.Exists()) sellNpc.Delete();
            sellNpc = null;
        }
    }

    void HandleSelling(Ped player)
    {
        if (currentDog == null || !currentDog.Exists()) return;
        if (player.Position.DistanceTo(sellPos) > sellRadius) return;

        DrawText3D(sellPos + new Vector3(0, 0, 1.0f), "~g~[E]~w~ - Ban Cho");
        if (!ActionPressed()) return;

        int price = defaultPrice;
        int p;
        if (heldModelName != null && prices.TryGetValue(heldModelName, out p)) price = p;

        Game.Player.Money += price;
        if (policeEnabled && clearOnSell)
        {
            Game.Player.WantedLevel = 0;
            Screen.ShowSubtitle("Da ban cho: +$" + price + " - het bi truy na", 3000);
        }
        else
        {
            Screen.ShowSubtitle("Da ban cho thanh cong: +$" + price, 2500);
        }

        Ped d = currentDog;
        d.Detach();
        d.Delete();
        StopAnim(player, CarryDict, CarryAnim);
        currentDog = null;
        holding = false;
        heldModelName = null;
    }

    // ===================== TIỆN ÍCH =====================
    static float Dist2D(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    void Bark(Ped dog)
    {
        if (dog != null && dog.Exists())
            Function.Call(Hash.PLAY_ANIMAL_VOCALIZATION, dog.Handle, 3, "bark");
    }

    // Không chặn game: nếu bộ hoạt ảnh chưa nạp xong thì bỏ qua, lần sau thử lại
    void PlayAnim(Ped ped, string dict, string anim, int flags, int duration)
    {
        if (ped.IsInVehicle()) return;
        Function.Call(Hash.REQUEST_ANIM_DICT, dict);
        if (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict)) return;
        Function.Call(Hash.TASK_PLAY_ANIM, ped.Handle, dict, anim, 8.0f, 8.0f, duration, flags, 0.0f, false, false, false);
    }

    void StopAnim(Ped ped, string dict, string anim)
    {
        Function.Call(Hash.STOP_ANIM_TASK, ped.Handle, dict, anim, 1.0f);
    }

    void DrawText3D(Vector3 pos, string text)
    {
        if (!Function.Call<bool>(Hash.GET_SCREEN_COORD_FROM_WORLD_COORD, pos.X, pos.Y, pos.Z, ox, oy)) return;
        DrawText2D(ox.GetResult<float>(), oy.GetResult<float>(), text);
    }

    void DrawText2D(float x, float y, string text)
    {
        Function.Call(Hash.SET_TEXT_FONT, 4);
        Function.Call(Hash.SET_TEXT_SCALE, 0.0f, 0.38f);
        Function.Call(Hash.SET_TEXT_COLOUR, 255, 255, 255, 220);
        Function.Call(Hash.SET_TEXT_OUTLINE);
        Function.Call(Hash.SET_TEXT_CENTRE, true);
        Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
        Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
        Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
    }

    // ===================== DỌN DẸP =====================
    void OnAborted(object sender, EventArgs e)
    {
        foreach (Ped d in dogs) if (d != null && d.Exists()) d.Delete();
        if (currentDog != null && currentDog.Exists()) currentDog.Delete();
        foreach (var p in pendingDelete) if (p.Key != null && p.Key.Exists()) p.Key.Delete();
        if (sellNpc != null && sellNpc.Exists()) sellNpc.Delete();
        if (iconBlip != null && iconBlip.Exists()) iconBlip.Delete();
        if (radiusBlip != null && radiusBlip.Exists()) radiusBlip.Delete();
        if (sellBlip != null && sellBlip.Exists()) sellBlip.Delete();
        Game.Player.Character.IsPositionFrozen = false;
    }
}
