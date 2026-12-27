/* Diet Planner: printing the shopping list and asking the AI for a meal. */
(function () {
    'use strict';

    var print = document.getElementById('print');
    if (print) {
        print.addEventListener('click', function () { window.print(); });
    }

    var form = document.getElementById('ai-meal-form');
    if (!form || !window.fetch) {
        return;
    }

    var button = form.querySelector('button');
    var status = document.getElementById('ai-meal-status');
    var place = document.getElementById('ai-meal');
    form.hidden = false;
    form.addEventListener('submit', function (event) {
        event.preventDefault();
        button.disabled = true;
        status.textContent = 'Asking the AI. This can take a minute.';
        fetch(form.action, { method: 'POST', credentials: 'same-origin', body: new URLSearchParams(new FormData(form)) }).then(function (response) {
            var isHtml = (response.headers.get('Content-Type') || '').indexOf('text/html') === 0;
            return response.text().then(function (text) {
                if (response.ok && isHtml && !response.redirected) {
                    place.innerHTML = text; // our own view, with all names encoded
                    place.hidden = false;
                    status.textContent = '';
                } else {
                    status.textContent = isHtml ? 'This did not work. Reload the page and try again.' : text;
                }
            });
        }).catch(function () {
            status.textContent = 'The connection failed. Try again.';
        }).then(function () {
            button.disabled = false;
        });
    });
}());
