/* The assistant: sends a question and shows the answer while it arrives. Questions and answers are added as text, never as HTML. Only the food facts are HTML: the site renders them from its own data. */
(function () {
    'use strict';

    var form = document.getElementById('chat-form');
    if (!form) {
        return;
    }

    var log = document.getElementById('chat-log');
    var start = document.getElementById('chat-start');
    var clear = document.getElementById('chat-clear');
    var wait = document.getElementById('chat-wait');
    var error = document.getElementById('chat-error');
    var send = document.getElementById('chat-send');
    var stop = document.getElementById('chat-stop');
    var box = document.getElementById('question');
    var running = null;

    function setRunning(controller) {
        running = controller;
        wait.hidden = !controller;
        send.hidden = !!controller;
        stop.hidden = !controller;
        log.setAttribute('aria-busy', String(!!controller));
        clear.hidden = !!controller || !log.children.length;
    }

    function addNote(text) {
        var note = document.createElement('p');
        note.className = 'small text-secondary mb-0';
        note.textContent = text;
        log.appendChild(note);
    }

    function ask() {
        var question = box.value.trim();
        if (running || !question) {
            return;
        }

        var body = new URLSearchParams(new FormData(form));
        var controller = new AbortController();
        var mine = document.createElement('div');
        mine.className = 'fl-chat-me';
        mine.textContent = question;
        log.appendChild(mine);
        var answer = null, finished = false;

        error.hidden = true;
        if (start) {
            start.hidden = true;
        }

        box.value = '';
        setRunning(controller);
        wait.scrollIntoView({ block: 'nearest' });

        function handle(line) {
            if (!answer && (line.type === 'text' || line.type === 'food' || line.type === 'done')) {
                answer = document.getElementById('chat-answer').content.firstElementChild.cloneNode(true);
                log.appendChild(answer);
            }

            if (line.type === 'food') {
                answer.querySelector('[data-food]').innerHTML = line.html;
                answer.querySelector('[data-body]').hidden = true; // until its first text
            } else if (line.type === 'text') {
                answer.querySelector('[data-body]').hidden = false;
                // Follow the answer only while its end is in view.
                var follow = wait.getBoundingClientRect().top < window.innerHeight;
                answer.querySelector('[data-text]').textContent += line.text;
                if (follow) {
                    wait.scrollIntoView({ block: 'nearest' });
                }
            } else if (line.type === 'done') {
                finished = true;
                form.elements.conversationId.value = line.conversationId;
                answer.querySelector('[data-body]').hidden = line.notice === '';
                if (line.notice !== null) {
                    // A fixed message takes the place of the whole answer.
                    answer.querySelector('[data-text]').textContent = line.notice;
                    answer.querySelectorAll('[data-ai]').forEach(function (part) { part.hidden = true; });
                    answer.querySelector('[data-notice]').hidden = false;
                }

                answer.querySelector('[data-cut-off]').hidden = !line.cutOff;
                if (line.used) {
                    answer.querySelector('[data-used]').hidden = false;
                    answer.querySelector('[data-used] span').textContent = line.used;
                }

                if (line.restarted) {
                    addNote('The assistant no longer had the messages before this question.');
                }
            } else {
                throw new Error(line.message);
            }
        }

        fetch(form.action, { method: 'POST', body: body, credentials: 'same-origin', signal: controller.signal }).then(function (response) {
            // Anything else is a page: signed out, or an expired form.
            if ((response.headers.get('Content-Type') || '').indexOf('application/x-ndjson') !== 0) {
                throw new Error('Your page has expired. Copy your question, reload the page and try again.');
            }

            var reader = response.body.getReader(), decoder = new TextDecoder(), rest = '';
            return (function read() {
                return reader.read().then(function (part) {
                    rest += decoder.decode(part.value || new Uint8Array(0), { stream: !part.done });
                    var lines = rest.split('\n');
                    rest = lines.pop();
                    lines.filter(Boolean).forEach(function (line) { handle(JSON.parse(line)); });
                    return part.done ? undefined : read();
                });
            }());
        }).then(function () {
            if (!finished) {
                throw new Error('The assistant could not finish the answer. Try again.');
            }
        }).catch(function (reason) {
            var stopped = reason.name === 'AbortError';
            if (stopped && answer) {
                answer.querySelector('[data-body]').hidden = false;
                answer.querySelector('[data-cut-off]').hidden = false;
                return;
            }

            // The question goes back into the box; an unfinished answer is not kept by the server either.
            mine.remove();
            if (answer) {
                answer.remove();
            }

            if (start && !log.children.length) {
                start.hidden = false;
            }

            if (!box.value) {
                box.value = question;
            }

            if (!stopped) {
                error.textContent = reason.name === 'TypeError' ? 'The site cannot be reached. Check your connection and try again.' : reason.message;
                error.hidden = false;
            }
        }).then(function () {
            setRunning(null);
            box.focus();
        });
    }

    form.addEventListener('submit', function (event) {
        event.preventDefault();
        ask();
    });

    // Enter sends, Shift+Enter starts a new line. Enter that confirms a Hindi or Telugu word does neither.
    box.addEventListener('keydown', function (event) {
        if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
            event.preventDefault();
            ask();
        }
    });

    stop.addEventListener('click', function () {
        if (running) {
            running.abort();
        }
    });

    if (start) {
        start.addEventListener('click', function (event) {
            if (event.target.tagName === 'BUTTON') {
                box.value = event.target.textContent;
                ask();
            }
        });
    }
}());
