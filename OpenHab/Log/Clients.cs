using System.Net.WebSockets;
using Microsoft.Extensions.Logging;

namespace SRF.Network.OpenHab.Log;

public static partial class Clients
{
    [LoggerMessage(LogLevel.Trace, "Waiting for next websocket frame on {uri}; state={state}")]
    public static partial void WaitingForNextWebSocketFrame(ILogger logger, Uri uri, WebSocketState? state);

    [LoggerMessage(LogLevel.Trace, "WebSocket frame received: count={count}, endOfMessage={endOfMessage}, messageType={messageType}, state={state}")]
    public static partial void WebSocketFrameReceived(ILogger logger, int count, bool endOfMessage, WebSocketMessageType messageType, WebSocketState? state);

    [LoggerMessage(LogLevel.Debug, "Transmitting {evtClass} event: {jsonEvent}")]
    public static partial void TransmittingEvent(ILogger logger, string evtClass, string jsonEvent);
}
