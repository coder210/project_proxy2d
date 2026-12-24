#include "clr_host.h"

#include <SDL3/SDL.h>
#include <SDL3/SDL_loadso.h>
#include <sloth/sloth.h>
#include "third_party/slothlite/modules/cs/sloth_csharp.h"
#include "third_party/slothlite/modules/cs/probe.h"   /* Android 启动阶段弹窗诊断；桌面编译为空 */

#include <cstdio>
#include <cstdlib>
#include <cstring>
#if defined(SLOTH_WIN)
#  include <direct.h>
#else
#  include <unistd.h>
#  include <sys/stat.h>   /* mkdir：Android 解包 levels/ data/ 时建目录 */
#endif

/* ---- C# 宿主状态（与 slothlite examples/csharp_host 同一套入口契约）---- */
static csx_p        s_csx = NULL;
static csx_method_p s_on_init = NULL;
static csx_method_p s_on_update = NULL;
static csx_method_p s_on_shutdown = NULL;

static int    s_smoke_frames = 0;
static int    s_net_smoke_frames = 0;
static int    s_frame = 0;
static Uint64 s_last_tick_ns = 0;
static bool   s_ready = false;
static const char* s_assembly = "SlothGame.dll";

static const int APP_W = 480;
static const int APP_H = 320;

#if defined(SLOTH_ANDROID)
/* 安卓是全屏窗口：保持 320 高、按屏幕比例放宽逻辑宽度（20:9 -> 约 711x320），
 * LETTERBOX 就不会再留左右黑边，虚拟摇杆/攻击键也能贴到真实屏幕边缘。
 * 桌面初始仍按 480x320 建窗；运行期由 GameHost.ApplyAdaptivePresentation
 * 每帧按窗口实际宽高比重算逻辑宽度，拉伸窗口同样不留黑边。 */
static int android_logical_width()
{
    const SDL_DisplayMode* dm = SDL_GetDesktopDisplayMode(SDL_GetPrimaryDisplay());
    if (!dm || dm->w <= 0 || dm->h <= 0) return APP_W;
    /* 游戏只跑横屏：不管系统报告的是竖屏还是横屏尺寸，都按长边/短边取比例。 */
    int dw = dm->w > dm->h ? dm->w : dm->h;
    int dh = dm->w > dm->h ? dm->h : dm->w;
    int lw = (int)((double)APP_H * (double)dw / (double)dh + 0.5);
    if (lw < APP_W) lw = APP_W;
    if (lw > 1024) lw = 1024;
    return lw & ~1;   /* 取偶数，缩放时少一点半像素 */
}
#endif

static int find_arg(int argc, char* argv[], const char* name)
{
    for (int i = 1; i < argc; ++i)
        if (std::strcmp(argv[i], name) == 0) return i;
    return -1;
}

/* 支持 "--mode=host" 与 "--mode host" 两种写法；返回参数值，缺省返回 NULL。 */
static const char* arg_value(int argc, char* argv[], const char* name)
{
    size_t n = std::strlen(name);
    for (int i = 1; i < argc; ++i)
    {
        if (std::strncmp(argv[i], name, n) == 0 && argv[i][n] == '=')
            return argv[i] + n + 1;
        if (std::strcmp(argv[i], name) == 0 && i + 1 < argc)
            return argv[i + 1];
    }
    return NULL;
}

static void set_env(const char* name, const char* value)
{
#if defined(SLOTH_WIN)
    _putenv_s(name, value);
#else
    setenv(name, value, 1);
#endif
}

/* 把 CWD 对齐到 exe 目录：SlothGame.dll / lib/ / fonts/ / sprites/ 都是相对路径，
 * 从仓库根或 IDE 启动时若不对齐，MONO_LIB_DIR="lib" 会解析到错误目录，
 * CLR 因找不到 CoreLib 而启动失败。 */
static void align_working_dir(const char* argv0)
{
#if defined(SLOTH_ANDROID)
    (void)argv0;
#else
    if (!argv0 || !*argv0) return;
    const char* sep = NULL;
    for (const char* p = argv0; *p; ++p)
        if (*p == '/' || *p == '\\') sep = p;
    if (!sep) return; // 经 PATH 启动，CWD 通常已是资源根
    size_t n = (size_t)(sep - argv0);
    if (n == 0 || n >= 1024) return;
    char dir[1024];
    std::memcpy(dir, argv0, n);
    dir[n] = '\0';
#if defined(SLOTH_WIN)
    (void)_chdir(dir);
#else
    (void)chdir(dir);
#endif
#endif
}

#if defined(SLOTH_ANDROID)
/* APK 的 assets/ 是压缩数据，不是文件系统目录；mono_set_dirs() 与
 * mono_set_assemblies_path() 要真实路径。首次启动把程序集从 assets 解到内部
 * 存储，再把两条路径都指过去。清单与 CMakeLists.txt 的部署保持一致。 */
static const char* const kAndroidClrLibs[] = {
    /* 核心（缺任一 mono_jit_init 直接 abort） */
    "System.Private.CoreLib.dll", "netstandard.dll",
    "System.Runtime.dll", "System.Collections.dll", "mscorlib.dll",
    /* SlothGame / Sloth.dll 实际用到的命名空间 */
    "System.IO.dll", "System.IO.FileSystem.dll", "System.IO.FileSystem.Primitives.dll",
    "System.Reflection.dll", "System.Reflection.Extensions.dll", "System.Reflection.Primitives.dll",
    "System.Globalization.dll", "System.Globalization.Extensions.dll",
    "System.Text.Encoding.dll", "System.Text.Encoding.Extensions.dll",
    "System.Runtime.InteropServices.dll", "System.Runtime.Extensions.dll",
    "System.Linq.dll", "System.Linq.Expressions.dll",
    "System.Threading.dll", "System.Threading.Tasks.dll", "System.Threading.Thread.dll",
    "System.Diagnostics.Debug.dll", "System.Diagnostics.Tools.dll",
    "System.Memory.dll", "System.Collections.Concurrent.dll",
    "System.Runtime.Serialization.Primitives.dll", "System.ComponentModel.Primitives.dll",
    "System.Runtime.CompilerServices.Unsafe.dll", "System.Console.dll",
    /* SlothGame 的引用闭包：JSON 关卡/角色数据、设置页 IP 枚举、MD5 校验。
     * 名单必须与 cmake/SlothBclWhitelist.cmake 的 SLOTH_BCL_KEEP 一致，
     * 少一个就在第一次 JIT 到该类型时闪退。 */
    "System.Text.Json.dll", "System.Text.Encodings.Web.dll",
    "System.Runtime.Loader.dll",
    "System.Reflection.Emit.ILGeneration.dll", "System.Reflection.Emit.Lightweight.dll",
    "System.Numerics.Vectors.dll", "System.Runtime.Intrinsics.dll",
    "System.Collections.NonGeneric.dll",
    "System.Diagnostics.Tracing.dll", "System.Diagnostics.DiagnosticSource.dll",
    "System.Net.Primitives.dll", "System.Net.NameResolution.dll",
    "System.Security.Cryptography.dll", "System.Formats.Asn1.dll",
    "System.Runtime.Numerics.dll",
    /* SlothLite 宿主与业务入口统一走 SlothGame.dll（程序集名 SlothGame）。 */
    "Sloth.dll", "SlothGame.dll", NULL
};

static bool copy_android_clr_lib(const char* dir, const char* name)
{
    char src[512], dst[512];
    /* BCL/Sloth.dll 在 assets/lib/；SlothGame.dll 在 assets 根。 */
    std::snprintf(src, sizeof(src), "lib/%s", name);
    size_t size = 0;
    void* data = SDL_LoadFile(src, &size);
    if (!data) {
        std::snprintf(src, sizeof(src), "%s", name);
        data = SDL_LoadFile(src, &size);
    }
    std::snprintf(dst, sizeof(dst), "%s%s", dir, name);
    if (!data) {
        SDL_LogError(SDL_LOG_CATEGORY_APPLICATION,
                     "[cs] read asset %s failed: %s", src, SDL_GetError());
        return false;
    }
    bool ok = SDL_SaveFile(dst, data, size);
    if (!ok)
        SDL_LogError(SDL_LOG_CATEGORY_APPLICATION,
                     "[cs] write %s failed: %s", dst, SDL_GetError());
    SDL_free(data);
    return ok;
}

/* C# 侧（GameWorld / CharacterCatalog / WeaponCatalog / SettingsStore）走 System.IO
 * 读 levels/*.tmj、data/*.json，而 APK 的 assets 不是文件系统目录，相对路径一定
 * File.Exists == false（关卡会退化成 1x1 空地图）。这里按原相对路径解到内部存储，
 * 再通过 JOY_DATA_DIR 把根目录告诉托管侧；桌面不设置该变量，行为保持不变。 */
static bool copy_android_data_asset(const char* dir, const char* rel)
{
    char dst[512];
    size_t size = 0;
    void* data = SDL_LoadFile(rel, &size);
    if (!data) return false;   /* 关卡文件不一定全部存在，缺了按"无地图"处理 */
    std::snprintf(dst, sizeof(dst), "%s%s", dir, rel);
    bool ok = SDL_SaveFile(dst, data, size);
    if (!ok)
        SDL_LogError(SDL_LOG_CATEGORY_APPLICATION,
                     "[cs] write %s failed: %s", dst, SDL_GetError());
    SDL_free(data);
    return ok;
}
#endif

static bool setup_clr_dirs()
{
#if defined(SLOTH_ANDROID)
    char* pref = SDL_GetPrefPath("proxy2d", "project_proxy2d");
    if (!pref) {
        SDL_LogError(SDL_LOG_CATEGORY_APPLICATION, "[cs] SDL_GetPrefPath failed: %s", SDL_GetError());
        return false;
    }
    for (int i = 0; kAndroidClrLibs[i]; ++i) {
        /* 少一个 BCL，mono_jit_init() 就因找不到 CoreLib 直接 abort，必须立刻终止。 */
        if (!copy_android_clr_lib(pref, kAndroidClrLibs[i])) {
            SDL_free(pref);
            return false;
        }
    }

    /* 关卡与数据文件同样解到内部存储，托管侧用 JOY_DATA_DIR 定位。 */
    {
        char sub[512];
        std::snprintf(sub, sizeof(sub), "%slevels", pref);
        (void)mkdir(sub, 0755);
        std::snprintf(sub, sizeof(sub), "%sdata", pref);
        (void)mkdir(sub, 0755);

        static const char* const kAndroidDataAssets[] = {
            "levels/level1.tmj", "levels/level2.tmj", "levels/level3.tmj",
            "levels/level4.tmj", "levels/level5.tmj", "levels/level6.tmj",
            "levels/level7.tmj", "levels/level8.tmj",
            "data/characters.json", "data/weapons.json", "data/resources.json",
            "tilesheet.png",
            NULL
        };
        int extracted = 0;
        for (int i = 0; kAndroidDataAssets[i]; ++i)
            if (copy_android_data_asset(pref, kAndroidDataAssets[i])) ++extracted;
        SDL_Log("[cs] data assets extracted: %d", extracted);
        setenv("JOY_DATA_DIR", pref, 1);
    }
    /* SLOTH_CLR_LIB_DIR 由 csx.c 的 Android mono embedding 读取，传给
     * mono_set_assemblies_path 定位 BCL/SlothGame.dll/Sloth.dll。 */
    setenv("SLOTH_CLR_LIB_DIR", pref, 1);
    setenv("MONO_PATH", pref, 1);
    setenv("MONO_LIB_DIR", pref, 1);
    SDL_Log("[cs] CLR dirs: %s", pref);
    SDL_free(pref);
#elif defined(SLOTH_WIN)
    _putenv_s("MONO_LIB_DIR", "lib");
#else
    setenv("MONO_LIB_DIR", "lib", 1);

    /* Linux/macOS 的 CoreLib P/Invoke 目标拆成独立 shim，libcoreclr 无 RUNPATH，
     * dlopen 不搜 exe 目录；按带 "./" 的相对路径预加载（CWD 已对齐 exe 目录），
     * 缺失的忽略。清单与 runtimes/<platform>/ 入库的 libSystem.* 一致。 */
    static const char* const kClrShims[] = {
        "libSystem.Native.so", "libSystem.Native.dylib",
        "libSystem.Globalization.Native.so", "libSystem.Globalization.Native.dylib",
        "libSystem.IO.Compression.Native.so", "libSystem.IO.Compression.Native.dylib",
        "libSystem.Net.Security.Native.so", "libSystem.Net.Security.Native.dylib",
        "libSystem.Security.Cryptography.Native.OpenSsl.so",
        "libSystem.Security.Cryptography.Native.OpenSsl.dylib",
        "libSystem.Security.Cryptography.Native.Apple.dylib",
        NULL
    };
    for (int i = 0; kClrShims[i]; ++i) {
        char path[512];
        std::snprintf(path, sizeof(path), "./%s", kClrShims[i]);
        if (!SDL_LoadObject(path)) SDL_ClearError();
    }
#endif
    return true;
}

bool clr_host_init(int argc, char* argv[])
{
    probe("H1 clr_host_init entered");
#if defined(SLOTH_ANDROID)
    /* 与 slothlite examples/csharp_host 的 sloth_examples_setup_mobile_display() 对齐：
     * 必须在 SlothGame 建窗之前设置，否则 Android 侧按系统/用户方向锁定，
     * 横版 480x320 只能占竖屏中的窄条。 */
    SDL_SetHint(SDL_HINT_ORIENTATIONS, "LandscapeLeft LandscapeRight");
    /* 与 joy_topdown_template/game.cpp 对齐：让安卓返回键以 SDL_SCANCODE_AC_BACK
     * 事件送达 C# 的 PauseComponent，而不是直接关闭 Activity。 */
    SDL_SetHint(SDL_HINT_ANDROID_TRAP_BACK_BUTTON, "1");
#endif
    align_working_dir(argc > 0 ? argv[0] : NULL);
    probe("H2 before setup_clr_dirs (unpack DLLs from assets)");
    if (!setup_clr_dirs()) return false;
    probe("H3 after setup_clr_dirs (DLLs unpacked OK)");

    int i = find_arg(argc, argv, "--smoke");
    if (i >= 0 && i + 1 < argc) s_smoke_frames = std::atoi(argv[i + 1]);
    i = find_arg(argc, argv, "--net-smoke");
    if (i >= 0 && i + 1 < argc) s_net_smoke_frames = std::atoi(argv[i + 1]);
    i = find_arg(argc, argv, "--assembly");
    if (i >= 0 && i + 1 < argc) s_assembly = argv[i + 1];

    /* 网络运行模式与服务器地址：C# 侧环境变量读取（OnInit 的入参契约保持不变）。 */
    {
        const char* mode = arg_value(argc, argv, "--mode");
        const char* ip = arg_value(argc, argv, "--server-ip");
        const char* port = arg_value(argc, argv, "--server-port");
        if (mode) set_env("PROXY2D_MODE", mode);
        if (ip) set_env("PROXY2D_SERVER_IP", ip);
        if (port) set_env("PROXY2D_SERVER_PORT", port);
        if (s_net_smoke_frames > 0) set_env("PROXY2D_NET_SMOKE", "1");
    }

    /* 不覆盖平台/驱动默认：视频与渲染后端由 SDL 默认或环境变量决定。
     * 无头环境（CI）由调用方设 SDL_VIDEODRIVER。 */
    if (s_smoke_frames <= 0 && s_net_smoke_frames <= 0) {
        SDL_SetHint(SDL_HINT_MAIN_CALLBACK_RATE, "60");
    }

    /* SDL 子系统由宿主显式初始化并逐项打日志：窗口由 C# 侧创建，
     * 无头环境下出问题时能看出卡在哪个子系统。 */
    {
        static const struct {
            const char  *name;
            SDL_InitFlags flag;
            bool         required;
        } kSteps[] = {
            { "VIDEO",    SDL_INIT_VIDEO,    true  },
            { "EVENTS",   SDL_INIT_EVENTS,   true  },
            { "AUDIO",    SDL_INIT_AUDIO,    false },
            { "GAMEPAD",  SDL_INIT_GAMEPAD,  false },
        };
        for (size_t k = 0; k < SDL_arraysize(kSteps); ++k) {
            SDL_Log("[host] SDL init %s ...", kSteps[k].name);
            if (!SDL_InitSubSystem(kSteps[k].flag)) {
                SDL_Log("[host] SDL init %s FAILED: %s", kSteps[k].name, SDL_GetError());
                if (kSteps[k].required) return false;
            }
        }
    }

    SDL_Log("[cs] creating CoreCLR, assembly=%s", s_assembly);
    probe("H4 before csx_create (see P1-P10 inside)");
    s_csx = csx_create();
    probe("H5 after csx_create");
    if (!s_csx) {
        probe("H5-FAIL csx_create returned NULL");
        SDL_LogError(SDL_LOG_CATEGORY_APPLICATION, "[cs] csx_create failed");
        return false;
    }
    probe("H6 before csx_load_assembly");
    if (!csx_load_assembly(s_csx, s_assembly)) {
        probe("H6-FAIL csx_load_assembly failed");
        SDL_LogError(SDL_LOG_CATEGORY_APPLICATION, "[cs] load assembly failed: %s", s_assembly);
        return false;
    }
    probe("H7 after csx_load_assembly");

    /* 本项目入口契约：SlothGame.SlothEntry.OnInit/OnUpdate/OnShutdown。
     * 名字与 joy examples 的 OnFrame 不同，宿主按字符串查找，必须与 C# 侧一致。 */
    s_on_init = csx_find_method(s_csx, "SlothGame", "SlothEntry", "OnInit", 3);
    s_on_update = csx_find_method(s_csx, "SlothGame", "SlothEntry", "OnUpdate", 1);
    s_on_shutdown = csx_find_method(s_csx, "SlothGame", "SlothEntry", "OnShutdown", 0);
    if (!s_on_init || !s_on_update || !s_on_shutdown) {
        SDL_LogError(SDL_LOG_CATEGORY_APPLICATION, "[cs] SlothEntry methods not found");
        return false;
    }

    {
        int w = APP_W, h = APP_H, smoke = s_smoke_frames;
#if defined(SLOTH_ANDROID)
        w = android_logical_width();
        SDL_Log("[cs] android logical size: %dx%d", w, h);
#endif
        void* args[3] = { &w, &h, &smoke };
        SDL_Log("[host] calling C# SlothEntry.OnInit(w=%d,h=%d,smoke=%d)", w, h, smoke);
        probe("H8 before calling C# SlothEntry.OnInit");
        csx_invoke_method(s_csx, s_on_init, args);
        probe("H9 after C# SlothEntry.OnInit returned");
    }

    s_last_tick_ns = SDL_GetTicksNS();
    s_ready = true;
    SDL_Log("[cs] CoreCLR ready");
    return true;
}

SDL_AppResult clr_host_event(SDL_Event* e)
{
    if (!s_ready) return SDL_APP_CONTINUE;
    switch (e->type) {
    case SDL_EVENT_KEY_DOWN:
        csx_input_key((int)e->key.scancode, true);
        break;
    case SDL_EVENT_KEY_UP:
        csx_input_key((int)e->key.scancode, false);
        break;
    case SDL_EVENT_TEXT_INPUT:
        /* 安卓软键盘/IME 只在这里吐文字：字符的合成按键事件是同一批里
         * down+up，轮询 key_down 看不到，必须单独攒文字给 C# */
        csx_input_text(e->text.text);
        break;
    case SDL_EVENT_TEXT_EDITING:
        /* 桌面输入法拼写（preedit）期间不能走按键兜底，否则拼音字母会被插进输入框 */
        csx_input_editing(e->edit.text);
        break;
    case SDL_EVENT_MOUSE_MOTION:
        csx_input_mouse_move(e->motion.x, e->motion.y);
        break;
    case SDL_EVENT_MOUSE_BUTTON_DOWN:
        csx_input_mouse_button((int)e->button.button, true);
        break;
    case SDL_EVENT_MOUSE_BUTTON_UP:
        csx_input_mouse_button((int)e->button.button, false);
        break;
    case SDL_EVENT_MOUSE_WHEEL:
        csx_input_wheel(e->wheel.y);
        break;
    case SDL_EVENT_QUIT:
        return SDL_APP_SUCCESS;
    default:
        break;
    }
    return SDL_APP_CONTINUE;
}

SDL_AppResult clr_host_iterate()
{
    if (!s_ready) return SDL_APP_FAILURE;

    float dt;
    if (s_smoke_frames > 0 || s_net_smoke_frames > 0) {
        dt = 1.0f / 60.0f;
    } else {
        Uint64 now = SDL_GetTicksNS();
        dt = (float)((double)(now - s_last_tick_ns) / (double)SDL_NS_PER_SECOND);
        s_last_tick_ns = now;
        if (dt < 0.0f) dt = 0.0f;
        if (dt > 0.1f) dt = 0.1f;
    }

    {
        void* args[1] = { &dt };
        csx_invoke_method(s_csx, s_on_update, args);
    }
    csx_input_end_frame();

    s_frame++;
    int budget = s_smoke_frames > 0 ? s_smoke_frames : s_net_smoke_frames;
    if (budget > 0 && s_frame >= budget) {
        std::printf("[cs] smoke finished: frames=%d exit=%d\n", s_frame, csx_host_exit_code());
        std::fflush(stdout);
        return csx_host_exit_code() == 0 ? SDL_APP_SUCCESS : SDL_APP_FAILURE;
    }
    if (csx_host_quit_requested())
        return csx_host_exit_code() == 0 ? SDL_APP_SUCCESS : SDL_APP_FAILURE;
    return SDL_APP_CONTINUE;
}

void clr_host_quit()
{
    if (s_csx && s_on_shutdown) csx_invoke_method(s_csx, s_on_shutdown, NULL);
    if (s_on_init) csx_method_free(s_on_init);
    if (s_on_update) csx_method_free(s_on_update);
    if (s_on_shutdown) csx_method_free(s_on_shutdown);
    if (s_csx) csx_release(s_csx);
    s_csx = NULL;
    s_ready = false;
}

bool clr_host_quit_requested()
{
    return s_ready && csx_host_quit_requested();
}

int clr_host_exit_code()
{
    return csx_host_exit_code();
}
