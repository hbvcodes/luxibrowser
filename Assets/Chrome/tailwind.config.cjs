module.exports = {
      content: { relative: true, files: ['./index.html', './chrome.js'] },
      theme: {
        extend: {
          colors: {
            obsidian: '#050507',
            'glass-base': 'rgba(18, 18, 22, 0.62)',
            'glass-elevated': 'rgba(24, 24, 29, 0.78)',
            'glass-pill': 'rgba(255, 255, 255, 0.06)',
            'glass-hover': 'rgba(255, 255, 255, 0.12)',
            'lavender': '#FFFFFF',
            'lavender-glow': '#E4E4E7',
            'cyan-tint': '#D4D4D8',
            'ink': '#FAFAFA',
            'ink-muted': '#B4B4BC',
            'ink-dim': '#9A9AA4',
            'emerald-ok': '#6EE7B7',
            'amber-warn': '#FCD34D',
            'rose-err': '#FDA4AF',
          },
          fontFamily: {
            display: ['"Plus Jakarta Sans"', 'sans-serif'],
            sans: ['"Inter"', 'sans-serif'],
            mono: ['"JetBrains Mono"', 'monospace'],
          },
          borderRadius: {
            'glass': '20px',
            'panel': '16px',
            'pill': '9999px',
          }
        }
      }
    };
