/* Keeps a signed-in user "online" on every page, so incoming messages count as delivered. */
(function () {
    'use strict';
    // The chat thread page has its own connection (chat.js).
    if (!window.signalR || document.getElementById('chat-messages')) return;
    var conn = new signalR.HubConnectionBuilder().withUrl('/hubs/chat').withAutomaticReconnect().build();
    var heartbeat = setInterval(function () {
        if (conn.state === signalR.HubConnectionState.Connected) conn.invoke('Heartbeat').catch(function () { });
    }, 30000);
    window.addEventListener('pagehide', function () { clearInterval(heartbeat); });
    conn.start().catch(function (e) { console.error(e); });
})();
