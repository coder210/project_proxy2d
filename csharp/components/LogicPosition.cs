namespace JoyGame.Components
{
    /// <summary>
    /// 逻辑坐标（对应模板 components/logic_position_component.h）：
    /// x/y 用 fp_t；prev_x/prev_y 保留上一逻辑帧，供渲染帧按节拍余数插值，
    /// 把 20Hz 的逻辑步进补成 60Hz 的平滑移动（只影响渲染，不进 checksum）。
    /// 本项目实体坐标是圆心，模板是矩形左上角 —— 唯一的数据含义差异。
    /// </summary>
    internal sealed class LogicPosition
    {
        public long X;
        public long Y;
        public long PrevX;
        public long PrevY;

        public LogicPosition(long x, long y)
        {
            X = x;
            Y = y;
            PrevX = x;
            PrevY = y;
        }

        /// <summary>逻辑帧推进时先存上一帧，供插值使用。</summary>
        public void BeginTick()
        {
            PrevX = X;
            PrevY = Y;
        }
    }
}
