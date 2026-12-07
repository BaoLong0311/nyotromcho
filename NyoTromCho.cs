// NyoTromCho - Bản port offline (GTA V PC, ScriptHookVDotNet v3) từ resource FiveM "nyo-tromcho".
// Cài đặt: chép NyoTromCho.cs + NyoTromCho.ini vào thư mục  GTA V\scripts\
// Yêu cầu: ScriptHookV + ScriptHookVDotNet v3.
// Lưu ý: bản gốc dùng QBCore (item, inventory, skillbar, InteractSound) nên đã thay bằng
// tiền trực tiếp (Game.Player.Money), thanh skillbar tự vẽ và âm thanh sủa có sẵn của game.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;

public class NyoTromCho : Script
{
    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);
    bool prevE = false, prevG = false, winKeyBroken = false;

    // ---------- CẤU HÌNH (đọc từ NyoTromCho.ini) ----------
    Vector3 zoneCenter;
    float zoneRadius;
    string[] dogModels;
    int maxSpawn, minHour, maxHour;
    bool debug, showBlip, dogBite;
    int biteChance, biteDamage;
    string zoneTitle;
    int zoneIcon, zoneColour, zoneAlpha, bigColour, bigAlpha;
    float zoneScale;

    bool allowBike, bikeAnyModel;
    string bikeModel;
    float bikeDistance;

    int skillSpeedMin, skillSpeedMax, skillRounds;
    float catchDistance;
    bool showHud;

    // chẩn đoán phím
    bool keyE = false;
    bool keyG = false;
    int lastControl = -1;
    int lastControlTime = 0;

    string sellNpcModel, sellBlipName;
    Vector3 sellPos;
    float sellHeading;
    int sellIcon, sellColour;
    bool sellShowBlip;
    Dictionary<string, int> prices = new Dictionary<string, int>();

    // ---------- TRẠNG THÁI ----------
    readonly Random rnd = new Random();
    readonly List<Ped> dogs = new List<Ped>();
    readonly List<KeyValuePair<Ped, int>> pendingDelete = new List<KeyValuePair<Ped, int>>();

    Blip iconBlip, radiusBlip;
    Ped sellNpc;
    Blip sellBlip;
    int nextSpawn = 0;

    bool catching = false;
    bool holding = false;
    Ped currentDog = null;
    string heldModelName = null;
    int nextBark = 0;

    // skillbar
    int sbRound, sbStart, sbDuration;
    float sbPos, sbWidth;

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

        dogModels = s.GetValue<string>("Dogs", "Models",
            "a_c_husky,a_c_poodle,a_c_pug,a_c_retriever,a_c_rottweiler,a_c_shepherd,a_c_westy")
            .Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < dogModels.Length; i++) dogModels[i] = dogModels[i].Trim();
        maxSpawn = s.GetValue<int>("Dogs", "MaxSpawn", 5);
        debug = s.GetValue<bool>("Dogs", "Debug", false);
        dogBite = s.GetValue<bool>("Dogs", "CanBite", true);
        biteChance = s.GetValue<int>("Dogs", "BiteChance", 10);
        biteDamage = s.GetValue<int>("Dogs", "BiteDamage", 10);

        showBlip = s.GetValue<bool>("Blip", "Show", true);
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
        catchDistance = s.GetValue<float>("Dogs", "CatchDistance", 2.5f);
        showHud = s.GetValue<bool>("Dogs", "ShowHud", true);

        sellNpcModel = s.GetValue<string>("Sell", "NpcModel", "a_m_m_hillbilly_02");
        sellPos = new Vector3(
            s.GetValue<float>("Sell", "X", 188.9946f),
            s.GetValue<float>("Sell", "Y", -851.800f),
            s.GetValue<float>("Sell", "Z", 31.166f));
        sellHeading = s.GetValue<float>("Sell", "Heading", 20.07f);
        sellBlipName = s.GetValue<string>("Sell", "BlipName", "Ban Cho");
        sellIcon = s.GetValue<int>("Sell", "Icon", 23);
        sellColour = s.GetValue<int>("Sell", "Colour", 1);
        sellShowBlip = s.GetValue<bool>("Sell", "ShowBlip", true);

        foreach (string m in dogModels)
            prices[m] = s.GetValue<int>("Prices", m, 100);
    }

    // ===================== VÒNG LẶP CHÍNH =====================
    void OnTick(object sender, EventArgs e)
    {
        PollWindowsKeys();
        Ped player = Game.Player.Character;
        if (player == null || !player.Exists()) return;

        int hour = World.CurrentTimeOfDay.Hours;
        bool active = hour >= minHour && hour <= maxHour;
        bool inZone = Dist2D(player.Position, zoneCenter) <= zoneRadius;

        UpdateZoneBlips(active);
        EnsureSellNpc();
        ProcessPendingDelete();

        // Người chơi chết / bị còng => thả chó (tương đương kiểm tra metadata QBCore)
        if (holding && (player.IsDead || player.IsCuffed))
            ReleaseDog(false);

        if (!active)
        {
            if (holding) ReleaseDog(true);
            ClearAllDogs();
        }
        else if (!inZone)
        {
            ClearAllDogs();
        }
        else
        {
            if (Game.GameTime >= nextSpawn)
            {
                nextSpawn = Game.GameTime + 1500;
                SpawnDog();
            }
            CleanupDogs();
        }

        if (active && inZone)
        {
            if (catching) RunSkillbar();
            else if (!holding) TryCatchDog(player);
        }

        if (holding) HandleHolding(player);

        HandleSelling(player);

        if (showHud) DrawHud(player, hour, active, inZone);
        keyE = false;
        keyG = false;
    }

    // Đường dự phòng: đọc thẳng trạng thái phím E/G của hệ thống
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

    // Nút "hành động": chỉ dùng phím E (và các lệnh E của game: Context/Pickup/Còi xe).
    static readonly int[] ActionControls = new int[] { 51, 38, 86 };

    bool ActionPressed()
    {
        if (keyE) return true;
        foreach (int c in ActionControls)
            if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, c)
                || Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 0, c))
                return true;
        return false;
    }

    bool ReleasePressed()
    {
        return keyG
            || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 47)
            || Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 0, 47);
    }

    void DrawHud(Ped player, int hour, bool active, bool inZone)
    {
        for (int i = 0; i < 360; i++)
        {
            if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, i))
            {
                lastControl = i; lastControlTime = Game.GameTime;
            }
        }
        if (keyE) { lastControl = 9999; lastControlTime = Game.GameTime; }

        Ped nd = GetNearbyDog(player);
        string dist = nd == null ? "-" : player.Position.DistanceTo(nd.Position).ToString("0.0") + "m";
        string btn = (Game.GameTime - lastControlTime < 3000)
            ? (lastControl == 9999 ? "phim E (KeyDown)" : "control " + lastControl) : "-";
        DrawText2D(0.5f, 0.2f,
            "~y~NyoTromCho~w~ | Gio:" + hour + (active ? " (ON)" : " (OFF)") +
            " | Trong vung:" + (inZone ? "CO" : "KHONG") +
            " | Cho:" + dogs.Count + " | Gan nhat:" + dist +
            " | Nut vua bam:" + btn);
    }

    // ===================== BLIP =====================
    void UpdateZoneBlips(bool active)
    {
        if (!showBlip) return;
        if (active)
        {
            if (iconBlip == null || !iconBlip.Exists())
            {
                iconBlip = World.CreateBlip(zoneCenter);
                iconBlip.Sprite = (BlipSprite)zoneIcon;
                iconBlip.Color = (BlipColor)zoneColour;
                iconBlip.Scale = zoneScale;
                iconBlip.Alpha = zoneAlpha;
                iconBlip.IsShortRange = true;
                iconBlip.Name = zoneTitle;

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

    // ===================== SPAWN / DỌN CHÓ =====================
    void SpawnDog()
    {
        if (dogs.Count >= maxSpawn || dogModels.Length == 0) return;

        string name = dogModels[rnd.Next(dogModels.Length)];
        Model model = new Model(name);
        if (!model.IsValid) return;
        if (!model.Request(1000)) return;

        float half = zoneRadius / 2f;
        float x = zoneCenter.X + (float)(rnd.NextDouble() * 2 - 1) * half;
        float y = zoneCenter.Y + (float)(rnd.NextDouble() * 2 - 1) * half;

        OutputArgument groundZ = new OutputArgument();
        bool ok = Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, x, y, zoneCenter.Z + 500f, groundZ, false);
        if (!ok) { model.MarkAsNoLongerNeeded(); return; }

        Vector3 pos = new Vector3(x, y, groundZ.GetResult<float>());
        Ped dog = World.CreatePed(model, pos, rnd.Next(0, 360));
        model.MarkAsNoLongerNeeded();
        if (dog == null || !dog.Exists()) return;

        dog.IsPersistent = true;
        dog.Task.WanderAround();
        dogs.Add(dog);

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
            if (d == currentDog) { dogs.RemoveAt(i); continue; }   // chó đang bế không tính vào giới hạn
            if (d.IsDead || d.IsInWater)
            {
                d.MarkAsNoLongerNeeded();
                d.Delete();
                dogs.RemoveAt(i);
            }
        }
    }

    void ClearAllDogs()
    {
        for (int i = dogs.Count - 1; i >= 0; i--)
        {
            Ped d = dogs[i];
            if (d != null && d.Exists() && d != currentDog)
            {
                d.MarkAsNoLongerNeeded();
                d.Delete();
            }
            dogs.RemoveAt(i);
        }
    }

    void ProcessPendingDelete()
    {
        for (int i = pendingDelete.Count - 1; i >= 0; i--)
        {
            if (Game.GameTime >= pendingDelete[i].Value)
            {
                Ped d = pendingDelete[i].Key;
                if (d != null && d.Exists()) { d.MarkAsNoLongerNeeded(); d.Delete(); }
                pendingDelete.RemoveAt(i);
            }
        }
    }

    // ===================== BẮT CHÓ =====================
    Ped GetNearbyDog(Ped player)
    {
        Ped best = null;
        float bestDist = 9999f;
        foreach (Ped d in dogs)
        {
            if (d == null || !d.Exists() || d.IsDead || d.IsAttached()) continue;
            float dist = player.Position.DistanceTo(d.Position);
            if (dist < bestDist) { bestDist = dist; best = d; }
        }
        return best;
    }

    void TryCatchDog(Ped player)
    {
        Ped dog = GetNearbyDog(player);
        if (dog == null) return;
        float dist = player.Position.DistanceTo(dog.Position);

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
        if (ActionPressed() && !catching && !holding)
        {
            catching = true;
            currentDog = dog;
            dog.IsPositionFrozen = true;
            if (onFoot) player.IsPositionFrozen = true;

            PlayAnim(player, "mini@repair", "fixing_a_ped", 1, -1);
            sbRound = 0;
            StartSkillRound(true);
            Screen.ShowSubtitle("Dang bat cho! Bam E khi vach trang nam trong vung xanh", 4000);
        }
    }

    void StartSkillRound(bool first)
    {
        sbDuration = rnd.Next(skillSpeedMin, skillSpeedMax + 1);
        sbPos = rnd.Next(20, 71);
        sbWidth = first ? rnd.Next(10, 21) : rnd.Next(8, 13);
        sbStart = Game.GameTime;
    }

    void RunSkillbar()
    {
        Ped player = Game.Player.Character;
        if (currentDog == null || !currentDog.Exists()) { EndCatch(); return; }

        float t = (Game.GameTime - sbStart) / (float)sbDuration;   // 0..1
        float cursor = t * 100f;

        // vẽ thanh
        const float cx = 0.5f, cy = 0.68f, w = 0.36f, h = 0.035f;
        Function.Call(Hash.DRAW_RECT, cx, cy, w + 0.004f, h + 0.008f, 0, 0, 0, 180);
        Function.Call(Hash.DRAW_RECT, cx, cy, w, h, 40, 40, 40, 220);
        float zoneLeft = cx - w / 2f + w * (sbPos / 100f);
        float zoneW = w * (sbWidth / 100f);
        Function.Call(Hash.DRAW_RECT, zoneLeft + zoneW / 2f, cy, zoneW, h, 80, 200, 120, 230);
        float curX = cx - w / 2f + w * (Math.Min(cursor, 100f) / 100f);
        Function.Call(Hash.DRAW_RECT, curX, cy, 0.004f, h + 0.012f, 255, 255, 255, 255);
        DrawText2D(cx, cy - 0.07f, "Bam ~g~E~w~ khi thanh trang nam trong vung xanh (" + (sbRound + 1) + "/" + skillRounds + ")");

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
        player.Task.ClearAllImmediately();
        player.IsPositionFrozen = false;
        dog.IsPositionFrozen = false;

        holding = true;
        heldModelName = ModelNameOf(dog);
        nextBark = Game.GameTime + rnd.Next(15000, 30001);
        Bark(dog);

        PlayAnim(player, "anim@heists@box_carry@", "idle", 50, -1);
        int bone = Function.Call<int>(Hash.GET_PED_BONE_INDEX, player.Handle, 28422);
        Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, dog.Handle, player.Handle, bone,
            0.01f, -0.1f, -0.1f, 50.0f, 50.0f, 50.0f, true, false, false, false, 1, true);

        Screen.ShowSubtitle("Da bat thanh cong mot con cho!", 3000);
    }

    void CatchFail(Ped player)
    {
        Ped dog = currentDog;
        player.Task.ClearAllImmediately();
        player.IsPositionFrozen = false;

        if (dog != null && dog.Exists())
        {
            dog.IsPositionFrozen = false;
            dogs.Remove(dog);

            if (dogBite && rnd.Next(1, 11) <= biteChance)
            {
                dog.Task.FightAgainst(player);
                player.Health = Math.Max(1, player.Health - biteDamage);
                Screen.ShowSubtitle("Ban da bi cho can!", 3000);
                Bark(dog);
            }
            else
            {
                Screen.ShowSubtitle("Cho da chay di!", 3000);
            }
            pendingDelete.Add(new KeyValuePair<Ped, int>(dog, Game.GameTime + 1500));
        }
        EndCatch();
    }

    void EndCatch()
    {
        catching = false;
        Ped player = Game.Player.Character;
        player.IsPositionFrozen = false;
        if (currentDog != null && currentDog.Exists()) currentDog.IsPositionFrozen = false;
        if (!holding) currentDog = null;
    }

    // ===================== ĐANG BẾ CHÓ =====================
    void HandleHolding(Ped player)
    {
        if (currentDog == null || !currentDog.Exists())
        {
            holding = false; currentDog = null;
            return;
        }

        if (!Function.Call<bool>(Hash.IS_ENTITY_PLAYING_ANIM, player.Handle, "anim@heists@box_carry@", "idle", 3))
            PlayAnim(player, "anim@heists@box_carry@", "idle", 50, -1);

        if (Game.GameTime >= nextBark)
        {
            Bark(currentDog);
            nextBark = Game.GameTime + rnd.Next(15000, 30001);
        }

        Screen.ShowHelpTextThisFrame("Nhan G de tha cho");
        if (ReleasePressed())
            ReleaseDog(true);
    }

    void ReleaseDog(bool clearTask)
    {
        if (currentDog != null && currentDog.Exists())
        {
            currentDog.Detach();
            currentDog.MarkAsNoLongerNeeded();
            currentDog.Task.WanderAround();
        }
        if (clearTask) Game.Player.Character.Task.ClearAllImmediately();
        currentDog = null;
        holding = false;
        heldModelName = null;
    }

    // ===================== BÁN CHÓ =====================
    void EnsureSellNpc()
    {
        if (sellNpc != null && sellNpc.Exists()) return;
        Model m = new Model(sellNpcModel);
        if (!m.IsValid || !m.Request(500)) return;

        sellNpc = World.CreatePed(m, new Vector3(sellPos.X, sellPos.Y, sellPos.Z - 1f), sellHeading);
        m.MarkAsNoLongerNeeded();
        if (sellNpc == null) return;
        sellNpc.IsInvincible = true;
        sellNpc.IsPersistent = true;
        sellNpc.BlockPermanentEvents = true;
        sellNpc.IsPositionFrozen = true;

        if (sellShowBlip && sellBlip == null)
        {
            sellBlip = World.CreateBlip(sellPos);
            sellBlip.Sprite = (BlipSprite)sellIcon;
            sellBlip.Color = (BlipColor)sellColour;
            sellBlip.Scale = 0.5f;
            sellBlip.IsShortRange = true;
            sellBlip.Name = sellBlipName;
        }
    }

    void HandleSelling(Ped player)
    {
        if (player.Position.DistanceTo(sellPos) > 2f) return;

        DrawText3D(sellPos, "~g~[E]~w~ - Ban Cho");
        if (!ActionPressed()) return;

        if (!holding || currentDog == null || !currentDog.Exists())
        {
            Screen.ShowSubtitle("Ban khong om bat ky con cho nao", 3000);
            return;
        }

        int price;
        if (heldModelName != null && prices.TryGetValue(heldModelName, out price))
        {
            Game.Player.Money += price;
            Screen.ShowSubtitle("Da ban cho thanh cong: +$" + price, 3000);
            Ped d = currentDog;
            d.Detach();
            d.Delete();
            currentDog = null;
            holding = false;
            heldModelName = null;
            player.Task.ClearAllImmediately();
        }
    }

    // ===================== TIỆN ÍCH =====================
    static float Dist2D(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    string ModelNameOf(Ped dog)
    {
        foreach (string n in dogModels)
            if (Game.GenerateHash(n) == dog.Model.Hash) return n;
        return null;
    }

    void Bark(Ped dog)
    {
        if (dog != null && dog.Exists())
            Function.Call(Hash.PLAY_ANIMAL_VOCALIZATION, dog.Handle, 3, "bark");
    }

    void PlayAnim(Ped ped, string dict, string anim, int flags, int duration)
    {
        if (ped.IsInVehicle()) return;   // ngồi trên xe thì không đè hoạt ảnh lái xe
        Function.Call(Hash.REQUEST_ANIM_DICT, dict);
        int guard = 0;
        while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict) && guard++ < 100)
            Script.Wait(10);
        Function.Call(Hash.TASK_PLAY_ANIM, ped.Handle, dict, anim, 8.0f, 8.0f, duration, flags, 0.0f, false, false, false);
    }

    void DrawText3D(Vector3 pos, string text)
    {
        OutputArgument ox = new OutputArgument();
        OutputArgument oy = new OutputArgument();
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
