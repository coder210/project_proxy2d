using System;
using ProjectProxy2D.Config;
using AudioBgm = Sloth.Audio.AudioBgm;
using AudioShot = Sloth.Audio.AudioShot;

namespace ProjectProxy2D.Audio
{
    /// <summary>UI 音效的三条用途（模板 ui_sfx.h）。</summary>
    internal enum UiSoundKind
    {
        Click = 0,   // 确认/导航
        Switch = 1,  // 开关类控件
        Tap = 2,     // 游戏内轻反馈
    }

    /// <summary>
    /// 模板 game_scene_common.cpp + ui_sfx.h 的音频移植：
    /// - 游戏内设备：footstep / bow 音效 + 循环 BGM（进关卡创建，离开关卡销毁）
    /// - UI 设备：独立设备，菜单点击音不随游戏场景销毁而中断
    /// - 设置页试听设备：独立播放 BGM，实时跟随“音乐”滑块
    /// 资源缺失或设备打开失败时静音继续运行，不反复重试。
    /// </summary>
    internal sealed class AudioManager
    {
        private const string FootstepPath = "audio/footstep.wav";
        private const string BowPath = "audio/bow.wav";
        private const string BgmPath = "audio/bgm.wav";
        private static readonly string[] UiPaths =
        {
            "audio/click-b.ogg",
            "audio/switch-a.ogg",
            "audio/tap-a.ogg",
        };

        private SettingsStore _settings;

        // 游戏内设备与句柄
        private uint _gameDev;
        private bool _gameInited;
        private AudioShot _footstep;
        private AudioShot _bow;
        private AudioBgm _bgm;

        // UI 设备与三条 shot
        private uint _uiDev;
        private bool _uiInited;
        private readonly AudioShot[] _uiShots = new AudioShot[3];

        // 设置页 BGM 试听
        private uint _previewDev;
        private AudioBgm _previewBgm;

        /// <summary>启动时调用：保存设置引用并预热 UI 音效，避免首次点击延迟。</summary>
        public void Initialize(SettingsStore settings)
        {
            _settings = settings;
            PrewarmUi();
        }

        /// <summary>预热 UI 音效（对应模板 main.cpp 的 UiSfx::prewarm）。</summary>
        public void PrewarmUi()
        {
            EnsureUi();
        }

        // ---------------- 游戏内音频 ----------------

        private bool EnsureGame()
        {
            if (_gameInited) return _gameDev != 0;
            _gameInited = true;
            _gameDev = OpenDevice("game");
            if (_gameDev == 0) return false;

            _footstep = CreateShot(FootstepPath, _gameDev);
            _bow = CreateShot(BowPath, _gameDev);

            float sfx = _settings != null ? _settings.SfxVolume : 1f;
            SetShotGain(_footstep, sfx);
            SetShotGain(_bow, sfx);
            return true;
        }

        /// <summary>进入关卡：创建并循环播放 BGM（对应模板 initControlsAndAudio）。</summary>
        public void StartBgm()
        {
            if (!EnsureGame()) return;
            if (_bgm != null) return;

            _bgm = CreateBgm(BgmPath, _gameDev);
            if (_bgm == null)
            {
                Sloth.Host.log("[audio] bgm unavailable (path=" + BgmPath + "), muted");
                return;
            }
            SetBgmGain(_bgm, _settings != null ? _settings.BgmVolume : 1f);
        }

        /// <summary>离开关卡：停止并销毁 BGM，释放游戏内设备（模板 destroyPlayerAudio）。</summary>
        public void StopGame()
        {
            DestroyBgm(ref _bgm);
            DestroyShot(ref _footstep);
            DestroyShot(ref _bow);
            if (_gameDev != 0)
            {
                try { Sloth.Audio.Engine.CloseDevice(_gameDev); } catch (Exception) { }
                _gameDev = 0;
            }
            _gameInited = false;
        }

        /// <summary>真正发射一支远程箭时播放（模板 player_shoot_system 同步点）。</summary>
        public void PlayBow()
        {
            if (!EnsureGame() || _bow == null) return;
            try { Sloth.Audio.Shot.Play(_bow); } catch (Exception) { }
        }

        // ---------------- UI 音效 ----------------

        private bool EnsureUi()
        {
            if (_uiInited) return _uiDev != 0;
            _uiInited = true;
            _uiDev = OpenDevice("ui");
            if (_uiDev == 0) return false;

            float sfx = _settings != null ? _settings.SfxVolume : 1f;
            for (int i = 0; i < _uiShots.Length; i++)
            {
                _uiShots[i] = CreateShot(UiPaths[i], _uiDev);
                SetShotGain(_uiShots[i], sfx);
            }
            return true;
        }

        public void PlayUi(UiSoundKind kind)
        {
            if (!EnsureUi()) return;
            int i = (int)kind;
            if (i < 0 || i >= _uiShots.Length) return;
            AudioShot shot = _uiShots[i];
            if (shot == null) return;
            try { Sloth.Audio.Shot.Play(shot); } catch (Exception) { }
        }

        // ---------------- 设置页试听 ----------------

        public void StartPreviewBgm()
        {
            if (_previewBgm != null) return;
            if (_previewDev == 0)
            {
                _previewDev = OpenDevice("preview");
                if (_previewDev == 0) return;
            }

            _previewBgm = CreateBgm(BgmPath, _previewDev);
            if (_previewBgm == null)
            {
                try { Sloth.Audio.Engine.CloseDevice(_previewDev); } catch (Exception) { }
                _previewDev = 0;
                return;
            }
            SetBgmGain(_previewBgm, _settings != null ? _settings.BgmVolume : 1f);
        }

        public void StopPreviewBgm()
        {
            DestroyBgm(ref _previewBgm);
            if (_previewDev != 0)
            {
                try { Sloth.Audio.Engine.CloseDevice(_previewDev); } catch (Exception) { }
                _previewDev = 0;
            }
        }

        // ---------------- 音量 ----------------

        public void SetBgmVolume(float volume)
        {
            SetBgmGain(_bgm, volume);
            SetBgmGain(_previewBgm, volume);
        }

        public void SetSfxVolume(float volume)
        {
            SetShotGain(_footstep, volume);
            SetShotGain(_bow, volume);
            for (int i = 0; i < _uiShots.Length; i++) SetShotGain(_uiShots[i], volume);
        }

        // ---------------- 释放 ----------------

        /// <summary>退出应用：释放全部句柄与设备（对应模板 main.cpp 的 UiSfx::shutdown）。</summary>
        public void Shutdown()
        {
            StopPreviewBgm();
            StopGame();
            for (int i = 0; i < _uiShots.Length; i++) DestroyShot(ref _uiShots[i]);
            if (_uiDev != 0)
            {
                try { Sloth.Audio.Engine.CloseDevice(_uiDev); } catch (Exception) { }
                _uiDev = 0;
            }
            _uiInited = false;
        }

        // ---------------- 底层辅助 ----------------

        private static uint OpenDevice(string tag)
        {
            try
            {
                uint dev = Sloth.Audio.Engine.OpenDevice();
                if (dev == 0) Sloth.Host.log("[audio] " + tag + " device unavailable, muted");
                return dev;
            }
            catch (Exception ex)
            {
                Sloth.Host.log("[audio] " + tag + " device error: " + ex.Message);
                return 0;
            }
        }

        // 按扩展名分派解码器：audio_shot_create 只能读 WAV，ogg/mp3/flac 走各自变体。
        private static string Ext(string path)
        {
            int dot = path.LastIndexOf('.');
            return dot < 0 ? string.Empty : path.Substring(dot).ToLowerInvariant();
        }

        private static AudioShot CreateShot(string relative, uint device)
        {
            try
            {
                switch (Ext(relative))
                {
                    case ".ogg": return Sloth.Audio.Shot.CreateOgg(relative, device);
                    case ".mp3": return Sloth.Audio.Shot.CreateMp3(relative, device);
                    case ".flac": return Sloth.Audio.Shot.CreateFlac(relative, device);
                    default: return Sloth.Audio.Shot.Create(relative, device);
                }
            }
            catch (Exception)
            {
                Sloth.Host.log("[audio] shot unavailable: " + relative);
                return null;
            }
        }

        private static AudioBgm CreateBgm(string relative, uint device)
        {
            try
            {
                switch (Ext(relative))
                {
                    case ".ogg": return Sloth.Audio.Bgm.CreateOgg(relative, device);
                    case ".mp3": return Sloth.Audio.Bgm.CreateMp3(relative, device);
                    case ".flac": return Sloth.Audio.Bgm.CreateFlac(relative, device);
                    default: return Sloth.Audio.Bgm.Create(relative, device);
                }
            }
            catch (Exception)
            {
                Sloth.Host.log("[audio] bgm unavailable: " + relative);
                return null;
            }
        }

        private static void SetShotGain(AudioShot shot, float gain)
        {
            if (shot == null) return;
            try { Sloth.Audio.Shot.SetGain(shot, gain); } catch (Exception) { }
        }

        private static void SetBgmGain(AudioBgm bgm, float gain)
        {
            if (bgm == null) return;
            try { Sloth.Audio.Bgm.SetGain(bgm, gain); } catch (Exception) { }
        }

        private static void DestroyShot(ref AudioShot shot)
        {
            if (shot == null) return;
            try { Sloth.Audio.Shot.Destroy(shot); } catch (Exception) { }
            GC.SuppressFinalize(shot);   // 已显式释放，避免终结器重复 Release
            shot = null;
        }

        private static void DestroyBgm(ref AudioBgm bgm)
        {
            if (bgm == null) return;
            try { Sloth.Audio.Bgm.Destroy(bgm); } catch (Exception) { }
            GC.SuppressFinalize(bgm);
            bgm = null;
        }
    }
}
