/* FitLife360 admin dashboard: renders the sign-ups line chart from the server-embedded JSON. */
(function () {
    'use strict';

    var dataElement = document.getElementById('signup-data');
    var canvas = document.getElementById('signupChart');
    if (!dataElement || !canvas || typeof window.Chart === 'undefined') {
        return;
    }

    var series;
    try {
        series = JSON.parse(dataElement.textContent || '[]');
    } catch (e) {
        return;
    }

    var rootStyles = getComputedStyle(document.documentElement);
    var green = (rootStyles.getPropertyValue('--fl-green') || '').trim() || '#15803d';
    var muted = (rootStyles.getPropertyValue('--fl-muted') || '').trim() || '#64748b';
    var grid = (rootStyles.getPropertyValue('--fl-border') || '').trim() || '#e2e8f0';

    var labels = [];
    var counts = [];
    for (var i = 0; i < series.length; i++) {
        labels.push(series[i].label);
        counts.push(series[i].count);
    }

    new window.Chart(canvas, {
        type: 'line',
        data: {
            labels: labels,
            datasets: [{
                label: 'New sign-ups',
                data: counts,
                borderColor: green,
                backgroundColor: 'rgba(21, 128, 61, 0.12)',
                borderWidth: 2,
                fill: true,
                tension: 0.3,
                pointRadius: series.length > 31 ? 0 : 3,
                pointHoverRadius: 5,
                pointBackgroundColor: green
            }]
        },
        options: {
            responsive: true,
            maintainAspectRatio: false,
            interaction: { mode: 'index', intersect: false },
            plugins: {
                legend: { display: false },
                tooltip: { displayColors: false }
            },
            scales: {
                x: {
                    grid: { display: false },
                    ticks: {
                        color: muted,
                        maxRotation: 0,
                        autoSkipPadding: 12,
                        maxTicksLimit: canvas.clientWidth < 500 ? 4 : 8
                    }
                },
                y: {
                    beginAtZero: true,
                    suggestedMax: 4,
                    grid: { color: grid },
                    ticks: { color: muted, precision: 0 }
                }
            }
        }
    });
})();
