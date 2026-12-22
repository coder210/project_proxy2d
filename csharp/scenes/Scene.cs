
using ProjectProxy2D.Input;
using SceneManager = Sloth.Scene.SceneManager;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 模板 scenes/scene.h 的 C# 移植：场景基类由 SceneManager 管理生命周期，
    /// 每条输入先 HandleEvent（场景级）再 HandleUiEvent（UI 级）。
    /// </summary>
    internal abstract class Scene
    {
        protected GameApp App { get; }
        public string Name { get; }

        protected Scene(GameApp app, string name)
        {
            App = app;
            Name = name;
        }

        public virtual void Load() { }
        /// <summary>
        /// 自适应逻辑宽度变化时调用。保留控件（Button/Scrollview/Inputbox 等）在 Load 里
        /// 只创建一次，布局必须在这里按新的 App.Width / App.UiOffsetX 重设。
        /// Painter 的即时绘制每帧用当前宽度，无需在这里处理。
        /// </summary>
        public virtual void Relayout() { }
        public virtual void HandleEvent(InputFrame input) { }
        public virtual void HandleUiEvent(InputFrame input) { }
        public virtual void Update(float dt) { }
        public virtual void Render() { }
        public virtual void Destroy() { }
    }
}
