namespace Client.Network.API
{
    // 応答待ちが完了した理由を明示する
    // Distinguishes how a packet wait completed
    public enum PacketWaitCompletionReason
    {
        NotReceived,
        Received,
        Timeout,
        DeserializeFailed,
        // サーバーが要求の処理に失敗したと応答した
        // The server answered that it failed to handle the request
        RequestFailed,
    }
}
