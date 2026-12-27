/* Personal tracking: one-measure charts and the live nutrition preview of a food entry. */
(function () {
    'use strict';

    function format(value) {
        return Number(value).toLocaleString('en-IN', { maximumFractionDigits: 1 });
    }

    function token(name, fallback) {
        return (getComputedStyle(document.documentElement).getPropertyValue(name) || '').trim() || fallback;
    }

    function draw(canvas) {
        var chart = JSON.parse(canvas.getAttribute('data-chart'));
        var green = token('--fl-green', '#15803d'), muted = token('--fl-muted', '#64748b');
        var isLine = chart.type === 'line';
        var data = {
            type: chart.type,
            label: chart.name,
            data: chart.values,
            borderColor: green,
            backgroundColor: green,
            order: 2
        };
        if (isLine) {
            data.borderWidth = 2;
            data.spanGaps = true;
            data.pointRadius = chart.values.length > 31 ? 0 : 4;
            data.pointHoverRadius = 6;
        } else {
            data.maxBarThickness = 24;
            data.borderRadius = 4;
        }

        var datasets = [data];
        if (chart.goal !== null) {
            datasets.push({
                type: 'line',
                label: chart.goalName,
                data: chart.labels.map(function () { return chart.goal; }),
                borderColor: muted,
                backgroundColor: muted,
                borderWidth: 2,
                borderDash: [6, 4],
                pointRadius: 0,
                pointHoverRadius: 0,
                order: 1
            });
        }

        new window.Chart(canvas, {
            type: chart.type,
            data: { labels: chart.labels, datasets: datasets },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                animation: false,
                interaction: { mode: 'index', intersect: false },
                plugins: {
                    legend: { display: false },
                    tooltip: {
                        callbacks: {
                            label: function (item) { return item.dataset.label + ': ' + format(item.parsed.y) + ' ' + chart.unit; }
                        }
                    }
                },
                scales: {
                    x: { grid: { display: false }, ticks: { color: muted, maxRotation: 0, autoSkipPadding: 12 } },
                    y: {
                        beginAtZero: !isLine,
                        grace: isLine ? '10%' : 0,
                        grid: { color: token('--fl-border', '#e2e8f0') },
                        ticks: { color: muted, maxTicksLimit: 6, callback: format }
                    }
                }
            }
        });
    }

    if (window.Chart) {
        Array.prototype.forEach.call(document.querySelectorAll('canvas[data-chart]'), draw);
    }

    var table = document.getElementById('food-values');
    if (table) {
        var grams = document.querySelector(table.getAttribute('data-grams'));
        grams.addEventListener('input', function () {
            var quantity = parseFloat(grams.value);
            Array.prototype.forEach.call(table.querySelectorAll('[data-per100]'), function (cell) {
                var per100 = cell.getAttribute('data-per100');
                if (per100 !== '') {
                    cell.textContent = quantity > 0 ? format(per100 * quantity / 100) + ' ' + cell.getAttribute('data-unit') : '–';
                }
            });
        });
    }
}());
