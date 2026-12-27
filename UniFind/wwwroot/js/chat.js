(function () {
    var box = document.getElementById('chat-messages');
    if (!box) return;
    var threadId = box.dataset.threadId;
    var userId = parseInt(box.dataset.userId, 10);
    var input = document.getElementById('chat-input');
    var sendBtn = document.getElementById('chat-send');
    var typingEl = document.getElementById('typing');
    var connectionEl = document.getElementById('chat-connection');
    function setConnection(connected, label) {
        if (!connectionEl) return;
        connectionEl.classList.toggle('connected', !!connected);
        connectionEl.textContent = label;
    }
    var typingTimer = null, lastTypingSent = 0;

    function scrollDown() { box.scrollTop = box.scrollHeight; }
    scrollDown();

    var ranks = { sent: 0, delivered: 1, read: 2 };
    var labels = { sent: 'أُرسلت', delivered: 'وصلت', read: 'انقرأت' };
    var pendingStatus = {};

    // A status only moves forward: sent -> delivered -> read.
    function setStatus(tick, status) {
        if (ranks[status] < ranks[tick.dataset.status]) return;
        tick.dataset.status = status;
        tick.className = 'material-symbols-outlined tick ' + status;
        tick.textContent = status === 'sent' ? 'done' : 'done_all';
        tick.title = labels[status];
        tick.setAttribute('aria-label', labels[status]);
    }

    function applyStatus(ids, status) {
        ids.forEach(function (id) {
            var row = box.querySelector('[data-mid="' + id + '"]');
            if (!row) { pendingStatus[id] = status; return; }
            var tick = row.querySelector('.tick');
            if (tick) setStatus(tick, status);
        });
    }

    function markRead() {
        if (document.visibilityState !== 'visible' || conn.state !== signalR.HubConnectionState.Connected) return;
        conn.invoke('MarkRead', threadId).catch(function (e) { console.error(e); });
    }

    function addMessage(m) {
        if (document.querySelector('[data-mid="' + m.messageId + '"]')) return;
        var mine = m.senderId === userId;

        var row = document.createElement('div');
        row.className = 'chat-row ' + (mine ? 'mine' : 'theirs');
        row.dataset.mid = m.messageId;

        var bubble = document.createElement('div');
        bubble.className = 'chat-bubble';
        bubble.textContent = m.body;

        var time = document.createElement('span');
        time.className = 'chat-time';
        time.textContent = m.time;

        var meta = document.createElement('span');
        meta.className = 'chat-meta';
        meta.dir = 'ltr';
        meta.appendChild(time);
        if (mine) {
            var tick = document.createElement('span');
            tick.setAttribute('role', 'img');
            tick.dataset.status = 'sent';
            setStatus(tick, pendingStatus[m.messageId] || (m.delivered ? 'delivered' : 'sent'));
            meta.appendChild(tick);
        }

        row.appendChild(bubble);
        row.appendChild(meta);
        box.appendChild(row);
        if (!mine) markRead();
        scrollDown();
        if (!mine && typingEl) typingEl.classList.remove('show');
    }

    var conn = new signalR.HubConnectionBuilder().withUrl('/hubs/chat').withAutomaticReconnect().build();
    conn.on('ReceiveMessage', addMessage);
    conn.on('MessageStatus', applyStatus);
    document.addEventListener('visibilitychange', markRead);
    conn.onreconnecting(function () { setConnection(false, 'انقطع الاتصال مؤقتاً…'); });
    conn.onclose(function () { setConnection(false, 'تعذر الاتصال — حدّث الصفحة للمحاولة'); });
    conn.on('ThreadClosed', function () { window.location.reload(); });
    conn.on('PeerTyping', function () {
        if (!typingEl) return;
        typingEl.classList.add('show');
        clearTimeout(typingTimer);
        typingTimer = setTimeout(function () { typingEl.classList.remove('show'); }, 2500);
    });

    function join() { return conn.invoke('JoinThread', threadId).then(function () { setConnection(true, 'الاتصال آمن ونشط'); markRead(); }); }
    conn.onreconnected(join);
    var presenceHeartbeat = setInterval(function () { if (conn.state === signalR.HubConnectionState.Connected) conn.invoke('Heartbeat').catch(function () { }); }, 30000);
    window.addEventListener('pagehide', function () { clearInterval(presenceHeartbeat); });
    conn.start().then(join).catch(function (e) { setConnection(false, 'تعذر الاتصال — أعد المحاولة بتحديث الصفحة'); console.error(e); });

    function uuid() {
        if (window.crypto && crypto.randomUUID) return crypto.randomUUID();
        return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, function (c) {
            var r = Math.random() * 16 | 0; return (c === 'x' ? r : (r & 3 | 8)).toString(16);
        });
    }

    function send() {
        if (!input) return;
        var text = input.value.trim();
        if (!text) return;
        sendBtn && (sendBtn.disabled = true);
        conn.invoke('SendMessage', threadId, uuid(), text).then(function () { input.value = ''; }).catch(function (e) { setConnection(false, 'لم تُرسل الرسالة — تحقق من الاتصال'); console.error(e); }).finally(function () { if (sendBtn) sendBtn.disabled = false; input.focus(); });
    }
    if (sendBtn) sendBtn.addEventListener('click', send);
    if (input) {
        input.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); send(); } });
        input.addEventListener('input', function () {
            var now = Date.now();
            if (now - lastTypingSent > 1500 && conn.state === signalR.HubConnectionState.Connected) {
                lastTypingSent = now;
                conn.invoke('Typing', threadId).catch(function () { });
            }
        });
    }

    document.querySelectorAll('.meet-chip').forEach(function (chip) {
        chip.addEventListener('click', function () {
            if (!input) return;
            input.value = chip.dataset.text;
            input.focus();
        });
    });
})();
