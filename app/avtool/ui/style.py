"""Gestaltung: ruhig, kontrastreich, grosse Bedienelemente fuer Finger und Stift."""
NAVY = "#1f3a5f"
ACCENT = "#00786e"
WARN = "#b03a2e"
BG = "#f5f6f8"
STUFE_FARBE = {"ROT": "#c0392b", "ORANGE": "#d37814", "GELB": "#a88c00", "GRAU": "#787878", "GRUEN": "#278c50"}
STUFE_TEXT = {"ROT": "Rot", "ORANGE": "Orange", "GELB": "Gelb", "GRAU": "Grau", "GRUEN": "Grün"}

QSS = f"""
* {{ font-family: 'Segoe UI', 'DejaVu Sans', sans-serif; font-size: 11pt; }}
QMainWindow, QDialog, QWidget#page {{ background: {BG}; }}
QLabel#h1 {{ font-size: 18pt; font-weight: bold; color: {NAVY}; }}
QLabel#h2 {{ font-size: 12pt; font-weight: bold; color: {NAVY}; }}
QLabel#hint {{ color: #666; font-size: 9.5pt; }}
QLabel#warn {{ color: {WARN}; font-weight: bold; }}
QPushButton {{ min-height: 44px; padding: 4px 14px; border: 1px solid #c3c8d0; border-radius: 6px; background: white; }}
QPushButton:pressed {{ background: #dfe6ee; }}
QPushButton:disabled {{ color: #999; background: #eee; }}
QPushButton#primary {{ background: {ACCENT}; color: white; font-weight: bold; border: none; }}
QPushButton#primary:pressed {{ background: #005f57; }}
QPushButton#danger {{ background: {WARN}; color: white; border: none; }}
QPushButton#nav {{ text-align: left; background: #2b4a73; color: white; border: none; min-height: 46px; }}
QPushButton#nav:pressed, QPushButton#nav:checked {{ background: #40628f; }}
QPushButton#kmode[aktiv="true"] {{ background: #ffd666; font-weight: bold; }}
QWidget#navbar {{ background: {NAVY}; }}
QWidget#navbar QLabel {{ color: white; }}
QWidget#header {{ background: {NAVY}; }}
QWidget#header QLabel {{ color: white; font-size: 12pt; font-weight: bold; }}
QLineEdit, QComboBox, QSpinBox, QDoubleSpinBox, QDateEdit {{ min-height: 38px; padding: 2px 8px; border: 1px solid #b9bfc9; border-radius: 5px; background: white; }}
QPlainTextEdit, QTextEdit, QTextBrowser {{ border: 1px solid #b9bfc9; border-radius: 5px; background: white; }}
QComboBox::drop-down {{ width: 36px; }}
QSpinBox::up-button, QSpinBox::down-button, QDateEdit::up-button, QDateEdit::down-button {{ width: 34px; }}
QCheckBox {{ spacing: 10px; min-height: 36px; }}
QCheckBox::indicator {{ width: 26px; height: 26px; }}
QListWidget, QTableWidget {{ background: white; border: 1px solid #b9bfc9; border-radius: 5px; }}
QListWidget::item {{ padding: 9px 6px; }}
QListWidget::item:selected, QTableWidget::item:selected {{ background: #d6e4f0; color: black; }}
QHeaderView::section {{ background: #e9edf2; padding: 7px; border: none; border-bottom: 1px solid #b9bfc9; font-weight: bold; }}
QTabBar::tab {{ min-height: 42px; min-width: 130px; padding: 2px 16px; background: #e3e7ed; border: 1px solid #c3c8d0; border-bottom: none;
               border-top-left-radius: 6px; border-top-right-radius: 6px; margin-right: 3px; }}
QTabBar::tab:selected {{ background: white; font-weight: bold; color: {NAVY}; }}
QTabWidget::pane {{ border: 1px solid #c3c8d0; background: {BG}; }}
QFrame#tile {{ background: white; border: 1px solid #cdd0d6; border-radius: 8px; }}
QFrame#tile QLabel#num {{ font-size: 20pt; font-weight: bold; color: {NAVY}; }}
QFrame#tile QLabel#cap {{ font-size: 9.5pt; color: #555; }}
QScrollBar:vertical {{ width: 22px; }}
QScrollBar:horizontal {{ height: 22px; }}
"""
