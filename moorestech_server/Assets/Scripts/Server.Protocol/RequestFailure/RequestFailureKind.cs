namespace Server.Protocol.RequestFailure
{
    // サーバーが要求を処理できなかった原因の種類。足すときは分類器とクライアントの翻訳キーを対で足す
    // Kinds of reasons the server failed a request; add the classifier case and the client localization key together
    public enum RequestFailureKind
    {
        Unknown = 0,
        ItemStackCountExceedsMaxStack = 1,
    }
}
