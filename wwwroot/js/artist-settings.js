(function register(mount) {
    window.addEventListener('it:init-page', mount);
    if (document.currentScript?.dataset.partialPage !== 'true') mount();
})(function mount() {
    'use strict';
    var root = document.getElementById('itAsLinks');
    var template = document.getElementById('itAsLinkTemplate');
    var add = document.getElementById('itAsAddLink');
    if (!root || !template || !add || root.dataset.artistReady) return;
    root.dataset.artistReady = 'true';

    var maxLinks = 5;
    var photoInput = document.getElementById('Profile_ProfilePhoto');
    var photoPreview = document.getElementById('itAsPhotoPreview');
    var photoInitial = document.getElementById('itAsPhotoInitial');
    var bio = document.getElementById('Profile_Bio');
    var bioCount = document.getElementById('itAsBioCount');

    function updateOtherLabel(row) {
        var select = row.querySelector('[data-as-platform]');
        var label = row.querySelector('.it-as-other-label');
        if (select && label) label.hidden = select.value !== 'Other';
    }

    function reindex() {
        Array.prototype.forEach.call(root.querySelectorAll('[data-as-link]'), function (row, index) {
            row.querySelectorAll('[data-field]').forEach(function (field) {
                field.name = 'Profile.Links[' + index + '].' + field.getAttribute('data-field');
                if (field.getAttribute('data-field') === 'IsPublic') field.value = 'true';
            });
            row.querySelectorAll('input, select').forEach(function (field) {
                var suffix = field.name.substring(field.name.lastIndexOf('.') + 1);
                var id = 'itAsLink' + index + suffix;
                field.id = id;
                var label = field.previousElementSibling;
                if (label && label.tagName === 'LABEL' && !field.closest('.it-as-link-public')) {
                    label.htmlFor = id;
                } else {
                    label = field.parentElement.querySelector('label[for]');
                    if (label) label.htmlFor = id;
                }
            });
            updateOtherLabel(row);
        });
        add.disabled = root.querySelectorAll('[data-as-link]').length >= maxLinks;
    }

    add.addEventListener('click', function () {
        if (root.querySelectorAll('[data-as-link]').length >= maxLinks) return;
        root.appendChild(template.content.cloneNode(true));
        reindex();
        var rows = root.querySelectorAll('[data-as-link]');
        rows[rows.length - 1].querySelector('[data-as-platform]').focus();
    });

    root.addEventListener('change', function (event) {
        if (event.target.matches('[data-as-platform]')) updateOtherLabel(event.target.closest('[data-as-link]'));
    });

    root.addEventListener('click', function (event) {
        var remove = event.target.closest('.it-as-remove');
        if (!remove) return;
        remove.closest('[data-as-link]').remove();
        reindex();
    });

    if (photoInput && photoPreview) {
        photoInput.addEventListener('change', function () {
            var file = photoInput.files && photoInput.files[0];
            if (!file) return;
            photoPreview.src = URL.createObjectURL(file);
            photoPreview.hidden = false;
            if (photoInitial) photoInitial.hidden = true;
        });
    }

    if (bio && bioCount) {
        bio.addEventListener('input', function () { bioCount.textContent = String(bio.value.length); });
    }

    reindex();
});
