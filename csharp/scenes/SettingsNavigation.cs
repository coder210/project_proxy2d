namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 设置域统一导航事件：设置主页与四个子场景（网络/声音/画面/按键绑定）之间的跳转
    /// 都走这一个事件码 + Route，取代原先散落在各场景里的魔法事件码。
    /// 由 GameApp.ProcessUserEvents 统一路由。
    /// </summary>
    internal static class SettingsNavigation
    {
        public const int Event = 0x9;

        public const int BackToMain = 1;
        public const int OpenNetwork = 2;
        public const int OpenAudio = 3;
        public const int OpenDisplay = 4;
        public const int OpenBindings = 5;
        public const int BackToSettings = 6;
    }
}
