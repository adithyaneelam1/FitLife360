/*
 * FitLife360 admin - food editor helpers (progressive enhancement only).
 * Every rule here is ALSO enforced on the server, which validates the image content itself.
 */
(function () {
    'use strict';

    // Licence "Other" needs a description: show the field only when it applies.
    var licence = document.querySelector('[data-license-select]');
    var other = document.querySelector('[data-license-other]');
    if (licence && other) {
        var sync = function () {
            other.hidden = licence.value !== 'Other';
        };
        licence.addEventListener('change', sync);
        sync();
    }

    // Quick checks before a long upload: type by extension and size (the server re-checks content).
    var form = document.querySelector('form[data-max-bytes]');
    var input = document.getElementById('ImageForm_Image');
    var status = document.getElementById('imageStatus');
    if (!form || !input || !status) {
        return;
    }

    var maxBytes = parseInt(form.getAttribute('data-max-bytes'), 10);

    function problem() {
        var file = input.files && input.files[0];
        if (!file) {
            return 'Choose an image file to upload.';
        }
        if (!/\.(jpe?g|png)$/i.test(file.name)) {
            return 'Only JPG and PNG images can be uploaded.';
        }
        if (file.size > maxBytes) {
            return 'The image is larger than 2 MB. Choose a smaller file.';
        }
        return null;
    }

    input.addEventListener('change', function () {
        var file = input.files && input.files[0];
        var message = file ? problem() : null;
        status.textContent = message || (file ? file.name + ' (' + Math.ceil(file.size / 1024) + ' KB)' : '');
        status.className = 'small ' + (message ? 'text-danger' : 'text-secondary');
        input.setAttribute('aria-invalid', message ? 'true' : 'false');
    });

    form.addEventListener('submit', function (e) {
        var message = problem();
        if (message) {
            e.preventDefault();
            status.textContent = message;
            status.className = 'small text-danger';
            input.setAttribute('aria-invalid', 'true');
            input.focus();
        }
    });
})();
