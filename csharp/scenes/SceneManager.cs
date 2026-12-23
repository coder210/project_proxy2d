using System;
using System.Collections.Generic;
using ProjectProxy2D.Input;
using Scene = Sloth.Scene.Scene;

namespace ProjectProxy2D.Scenes
{
    /// <summary>
    /// 模板 scenes/scene_manager.cpp 的 C# 移植：
    /// adopt = 旧场景 Destroy → 新场景 Load → 接管；
    /// requestTransition 只登记 pending，processPending 才真正替换。
    /// 本项目的输入是轮询快照，没有 SDL 用户事件，所以 requestTransition 直接登记，
    /// 由 Tick 末尾 processPending 消费（对应模板收到 TRANSITION_EVENT 后的调用）。
    ///
    /// 另提供压栈/弹栈导航（RequestPush / RequestPop）：进入子场景时保留父场景实例，
    /// 返回时恢复（不重新 Load，不丢编辑态）。设置主页 ↔ 四个设置子场景走这套。
    /// </summary>
    internal sealed class SceneManager
    {
        private Scene _current;
        private Action _pending;
        private readonly Stack<Scene> _stack = new Stack<Scene>();
        private readonly Queue<KeyValuePair<int, int>> _events = new Queue<KeyValuePair<int, int>>();

        /// <summary>模板 push_user_event：场景只入队，事件由宿主统一路由。</summary>
        public void PostUserEvent(int type, int code)
        {
            _events.Enqueue(new KeyValuePair<int, int>(type, code));
        }

        public bool TryDequeueEvent(out int type, out int code)
        {
            if (_events.Count == 0) { type = 0; code = 0; return false; }
            KeyValuePair<int, int> e = _events.Dequeue();
            type = e.Key;
            code = e.Value;
            return true;
        }

        public Scene Current => _current;
        public string CurrentName => _current != null ? _current.Name : "";

        /// <summary>窗口/逻辑宽度变化后通知当前场景重排保留控件。</summary>
        public void Relayout()
        {
            if (_current != null) _current.Relayout();
        }

        private static void Adopt(ref Scene slot, Scene next)
        {
            if (next == null) return;
            if (slot != null) slot.Destroy();
            next.Load();
            slot = next;
        }

        public void Push(Scene next) => Adopt(ref _current, next);

        public void Change(Scene next) => Adopt(ref _current, next);

        /// <summary>只登记目标，不立即替换（模板 setPending）。</summary>
        public void SetPending(Scene next)
        {
            _pending = next == null ? (Action)null : () => Adopt(ref _current, next);
        }

        /// <summary>登记过渡目标（模板 requestTransition；用户事件由 Tick 末尾统一消费）。</summary>
        public void RequestTransition(Scene next)
        {
            if (next == null) return;
            _pending = () => Adopt(ref _current, next);
        }

        /// <summary>登记压栈进入子场景：保留当前场景实例，帧末执行。</summary>
        public void RequestPush(Scene next)
        {
            if (next == null) return;
            _pending = () => PushScene(next);
        }

        /// <summary>登记弹栈返回父场景：销毁当前子场景，帧末执行。</summary>
        public void RequestPop()
        {
            _pending = PopScene;
        }

        private void PushScene(Scene next)
        {
            if (_current != null) _stack.Push(_current);
            next.Load();
            _current = next;
        }

        private void PopScene()
        {
            if (_stack.Count == 0) return;
            if (_current != null) _current.Destroy();
            _current = _stack.Pop();
            // 子场景期间窗口宽度可能变化，恢复时按需重排（Relayout 内部有宽度缓存）。
            _current.Relayout();
        }

        /// <summary>消费 pending（模板 processPending）。</summary>
        public void ProcessPending()
        {
            if (_pending == null) return;
            Action action = _pending;
            _pending = null;
            action();
        }

        public void HandleEvent(InputFrame input)
        {
            if (_current == null) return;
            _current.HandleEvent(input);
            _current.HandleUiEvent(input);
        }

        public void Update(float dt)
        {
            if (_current != null) _current.Update(dt);
        }

        public void Render()
        {
            if (_current != null) _current.Render();
        }

        public void Reset()
        {
            if (_current != null)
            {
                _current.Destroy();
                _current = null;
            }
            while (_stack.Count > 0) _stack.Pop().Destroy();
            _pending = null;
        }
    }
}
