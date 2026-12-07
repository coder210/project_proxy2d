
using JoyGame.Input;
using SceneManager = Joy.Scene.SceneManager;

namespace JoyGame.Scenes
{
    /// <summary>
    /// 模板 scenes/scene.h 的 C# 移植：场景基类由 SceneManager 管理生命周期，
    /// 每条输入先 HandleEvent（场景级）再 HandleUiEvent（UI 级）。
    /// </summary>
    internal abstract class Scene
    {
        protected GameHost App { get; }
        public string Name { get; }

        protected Scene(GameHost app, string name)
        {
            App = app;
            Name = name;
        }

        public virtual void Load() { }
        public virtual void HandleEvent(InputSnapshot input) { }
        public virtual void HandleUiEvent(InputSnapshot input) { }
        public virtual void Update(float dt) { }
        public virtual void Render() { }
        public virtual void Destroy() { }
    }
}
