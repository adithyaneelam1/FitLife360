/* Breathing and meditation timer. Reads the phases (name, seconds) and rounds from the page. */
(function () {
    'use strict';

    var root = document.getElementById('wellness-timer');
    if (!root) {
        return;
    }

    var phases = JSON.parse(root.getAttribute('data-phases')).filter(function (p) { return p.seconds > 0; });
    var rounds = parseInt(root.getAttribute('data-rounds'), 10);
    var circle = root.querySelector('.fl-breath');
    var phaseText = root.querySelector('[data-timer="phase"]');
    var countText = root.querySelector('[data-timer="count"]');
    var roundText = root.querySelector('[data-timer="round"]');
    var toggle = root.querySelector('[data-timer="toggle"]');
    var reset = root.querySelector('[data-timer="reset"]');
    var timer = null, phase, round, remaining, endsAt;

    function format(seconds) {
        return seconds < 60 && phases.length > 1 ? String(seconds) : Math.floor(seconds / 60) + ':' + ('0' + seconds % 60).slice(-2);
    }

    function show() {
        countText.textContent = format(Math.max(0, Math.ceil(remaining / 1000)));
        if (roundText) {
            roundText.textContent = 'Round ' + (round + 1) + ' of ' + rounds;
        }
    }

    function size(phaseName, milliseconds) {
        circle.style.transform = '';
        circle.style.transitionDuration = milliseconds + 'ms';
        if (phaseName === 'Breathe in') {
            circle.classList.add('fl-breath-full');
        } else if (phaseName === 'Breathe out') {
            circle.classList.remove('fl-breath-full');
        }
    }

    function begin() {
        remaining = phases[phase].seconds * 1000;
        endsAt = Date.now() + remaining;
        phaseText.textContent = phases[phase].name;
        size(phases[phase].name, remaining);
        show();
    }

    function stop() {
        clearInterval(timer);
        timer = null;
    }

    function clear(message) {
        stop();
        phase = 0;
        round = 0;
        remaining = phases[0].seconds * 1000;
        circle.style.transform = '';
        circle.style.transitionDuration = '300ms';
        circle.classList.remove('fl-breath-full');
        phaseText.textContent = message;
        toggle.textContent = 'Start';
        show();
    }

    function tick() {
        remaining = endsAt - Date.now();
        if (remaining > 0) {
            show();
            return;
        }

        phase++;
        if (phase === phases.length) {
            phase = 0;
            round++;
        }

        if (round === rounds) {
            clear('Finished. Well done.');
        } else {
            begin();
        }
    }

    toggle.addEventListener('click', function () {
        if (timer) {
            stop();
            remaining = endsAt - Date.now();
            circle.style.transform = getComputedStyle(circle).transform;
            circle.style.transitionDuration = '0ms';
            phaseText.textContent = 'Paused';
            toggle.textContent = 'Continue';
            return;
        }

        if (toggle.textContent === 'Continue') {
            endsAt = Date.now() + remaining;
            phaseText.textContent = phases[phase].name;
            size(phases[phase].name, Math.max(0, remaining));
        } else {
            begin();
        }

        toggle.textContent = 'Pause';
        timer = setInterval(tick, 200);
    });

    reset.addEventListener('click', function () { clear('Ready'); });
    clear('Ready');
}());
