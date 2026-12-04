namespace Game.Gear.Sync.Diff
{
    // サーバーで起きた外部入力の変化を、次の歯車tickで取り出されるまで溜める
    // Accumulates the external input changes that happened on the server until the next gear tick takes them
    // 入れ物を2つ持って交互に使う。取り出した差分は、次に取り出すまで中身が変わらない
    // Two instances are used alternately; a taken diff keeps its contents until the next take
    public sealed class GearNetworkDiffRecorder
    {
        private GearTickDiff _recording = new();
        private GearTickDiff _taken = new();

        public void RecordGeneratorOutput(int gearIndex, float rpm, float torque)
        {
            _recording.AddGeneratorOutput(gearIndex, rpm, torque);
        }

        public void RecordTorqueRequestRate(int gearIndex, float rate)
        {
            _recording.AddTorqueRequestRate(gearIndex, rate);
        }

        // 溜まった分を1tickの差分として取り出し、記録側を空にする
        // Takes the accumulated records as one tick's diff and empties the recording side
        public GearTickDiff TakeTickDiff()
        {
            var taken = _recording;
            _recording = _taken;
            _recording.Clear();
            _taken = taken;
            return taken;
        }

        // 網を作り直したら、古い歯車番号で溜めた分を捨てる(作り直しは入力の今の値を読むので、捨てた分は全量に入っている)
        // On a rebuild the records taken under the old gear indices are dropped (the rebuild reads the current input values, so the dropped ones are already in the full state)
        public void Clear()
        {
            _recording.Clear();
        }
    }
}
