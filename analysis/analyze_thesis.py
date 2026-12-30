"""
Masters of War - Bitirme Tezi Istatistiksel Analiz ve Grafik Uretici
====================================================================
Bu script, C# simulatorunun analysis/data/ altina urettigi CSV dosyalarini okuyarak:
  1. Tablo 1 ozet istatistiklerini ve AI-2 ayni turda bitirme olasiligi
     (ilk oynayan avantaji analitik saglamasi) hesabini yapar.
  2. Tablo 2 icin kesin iki yonlu binom p-degerlerini, Kalkan'in net atis
     esdegerini (brut - 1) ve "1 net atis ~ X puan kazanma orani" iliskisini hesaplar.
  3. Tablo 3 puan butcesi deneyini ve saf sans beklenen sapma (~0.89 puan)
     referans degerini raporlar.
  4. Tez raporu icin 300 DPI yuksek cozunurluklu 4 adet Turkce grafik uretir:
       - analysis/figures/fig1_ai_turn_distributions.png
       - analysis/figures/fig2_probability_heatmap.png
       - analysis/figures/fig3_ability_win_rates.png
       - analysis/figures/fig4_budget_comparison.png

Kullanim (proje kok dizininden):
    python analysis/analyze_thesis.py
"""

from __future__ import annotations

import math
from pathlib import Path
import numpy as np
import pandas as pd
from scipy.stats import binomtest
import matplotlib.pyplot as plt
import matplotlib.patches as patches


# --- Yollar ---
SCRIPT_DIR = Path(__file__).resolve().parent
DATA_DIR = SCRIPT_DIR / "data"
FIG_DIR = SCRIPT_DIR / "figures"
SUMMARY_PATH = SCRIPT_DIR / "thesis_stats_summary.txt"


def setup_matplotlib_style() -> None:
    plt.rcParams.update({
        "figure.dpi": 150,
        "savefig.dpi": 300,
        "font.family": "DejaVu Sans",
        "font.size": 10.5,
        "axes.titlesize": 12,
        "axes.titleweight": "bold",
        "axes.labelsize": 10.5,
        "axes.edgecolor": "#334155",
        "axes.linewidth": 0.9,
        "grid.color": "#CBD5E1",
        "grid.linestyle": "--",
        "grid.alpha": 0.6,
        "legend.frameon": True,
        "legend.facecolor": "white",
        "legend.edgecolor": "#CBD5E1",
    })


def read_csv_safe(path: Path) -> pd.DataFrame:
    """Virgullu veya noktali ondalik ayracli CSV'leri guvenle okur."""
    df = pd.read_csv(path)
    for col in df.columns:
        if df[col].dtype == object:
            sample = df[col].dropna().astype(str).head(20)
            if len(sample) > 0 and sample.str.match(r"^-?\d+,\d+$").all():
                df[col] = df[col].astype(str).str.replace(",", ".", regex=False).astype(float)
    return df


def format_p_value(p: float) -> str:
    if p < 1e-4:
        return f"{p:.2e}"
    return f"{p:.4f}"


def compute_tie_probability(turns: np.ndarray) -> float:
    """Ayni tur sayisinda bitirme olasiligi: sum_k P(T = k)^2."""
    _, counts = np.unique(turns, return_counts=True)
    probs = counts / counts.sum()
    return float(np.sum(probs ** 2))


def paired_diff_ci95(baseline: np.ndarray, test: np.ndarray) -> tuple[float, float]:
    diff = baseline - test
    mean = float(np.mean(diff))
    std = float(np.std(diff, ddof=1))
    ci95 = 1.96 * std / math.sqrt(len(diff))
    return mean, ci95


def compute_probability_grid(
    board_size: int,
    ship_sizes: list[int],
    misses: set[tuple[int, int]],
    hits: set[tuple[int, int]],
) -> np.ndarray:
    """ProbabilityAI ile birebir ayni olasilik yogunlugu hesaplamasi."""
    grid = np.zeros((board_size, board_size), dtype=float)
    has_hits = len(hits) > 0

    for size in ship_sizes:
        # Yatay yerlesimler
        for y in range(board_size):
            for x in range(board_size - size + 1):
                cells = [(x + i, y) for i in range(size)]
                if any(c in misses for c in cells):
                    continue
                overlap = sum(1 for c in cells if c in hits)
                weight = (1.0 + 12.0 * overlap) if (has_hits and overlap > 0) else (0.15 if has_hits else 1.0)
                for cx, cy in cells:
                    if (cx, cy) not in hits:
                        grid[cy, cx] += weight

        # Dikey yerlesimler
        for y in range(board_size - size + 1):
            for x in range(board_size):
                cells = [(x, y + i) for i in range(size)]
                if any(c in misses for c in cells):
                    continue
                overlap = sum(1 for c in cells if c in hits)
                weight = (1.0 + 12.0 * overlap) if (has_hits and overlap > 0) else (0.15 if has_hits else 1.0)
                for cx, cy in cells:
                    if (cx, cy) not in hits:
                        grid[cy, cx] += weight

    total = grid.sum()
    if total > 0:
        grid = (grid / total) * 100.0
    return grid


# --- Grafik Fonksiyonlari ---

def plot_fig1_ai_distributions(ai0: np.ndarray, ai1: np.ndarray, ai2: np.ndarray) -> None:
    fig, ax = plt.subplots(figsize=(9.2, 5.2))
    bins = np.arange(17, 102, 2)

    series = [
        (ai0, "AI-0 · Rastgele", "#94A3B8", "#475569"),
        (ai1, "AI-1 · Avla/Hedefle + Parite", "#F59E0B", "#B45309"),
        (ai2, "AI-2 · Olasılık Yoğunluğu", "#0284C7", "#0369A1"),
    ]

    for data, label, fill_color, line_color in series:
        med = float(np.median(data))
        mean = float(np.mean(data))
        ax.hist(
            data,
            bins=bins,
            density=True,
            alpha=0.38,
            color=fill_color,
            edgecolor=line_color,
            linewidth=0.7,
            label=f"{label}  (Ort: {mean:.1f}, Med: {med:.0f})",
        )
        ax.axvline(med, color=line_color, linestyle="--", linewidth=1.8)

    # Medyan etiketleri
    ymax = ax.get_ylim()[1]
    ax.text(float(np.median(ai2)) - 1.5, ymax * 0.90, f"Med: {np.median(ai2):.0f}", color="#0369A1", ha="right", fontweight="bold", fontsize=9.5)
    ax.text(float(np.median(ai1)) + 1.5, ymax * 0.80, f"Med: {np.median(ai1):.0f}", color="#B45309", ha="left", fontweight="bold", fontsize=9.5)
    ax.text(float(np.median(ai0)) - 1.5, ymax * 0.90, f"Med: {np.median(ai0):.0f}", color="#334155", ha="right", fontweight="bold", fontsize=9.5)

    ax.set_title("Klasik 10×10 Tahtada Yapay Zeka Seviyelerinin Tur Dağılımı (n = 10.000 Maç)")
    ax.set_xlabel("Filoyu Batırmak İçin Gereken Toplam Atış (Tur) Sayısı")
    ax.set_ylabel("Olasılık Yoğunluğu")
    ax.set_xlim(17, 101)
    ax.grid(True, axis="y")
    ax.legend(loc="upper left", fontsize=9.2)

    fig.tight_layout()
    fig.savefig(FIG_DIR / "fig1_ai_turn_distributions.png")
    plt.close(fig)


def plot_fig2_probability_heatmap() -> None:
    fleet = [5, 4, 3, 3, 2]
    grid_hunt = compute_probability_grid(10, fleet, misses=set(), hits=set())

    # Ornek orta-oyun hedefleme durumu: birkac iska + yatay 2 ardisik isabet (D5, E5)
    sample_misses = {(1, 1), (7, 2), (2, 7), (8, 7), (4, 2), (6, 4), (2, 4)}
    sample_hits = {(3, 4), (4, 4)}
    grid_target = compute_probability_grid(10, [5, 4, 3, 2], misses=sample_misses, hits=sample_hits)

    fig, axes = plt.subplots(1, 2, figsize=(11.2, 5.0))
    cols = [chr(ord("A") + i) for i in range(10)]
    rows = [str(i + 1) for i in range(10)]

    panels = [
        (axes[0], grid_hunt, "Avlanma Fazı (Başlangıç Tahtası)", set(), set()),
        (axes[1], grid_target, "Hedefleme Fazı (D5–E5 İsabet Sonrası)", sample_misses, sample_hits),
    ]

    for ax, grid, title, misses, hits in panels:
        im = ax.imshow(grid, cmap="YlGnBu", origin="upper", aspect="equal")
        ax.set_title(title, pad=10)
        ax.set_xticks(range(10))
        ax.set_xticklabels(cols, fontweight="bold")
        ax.set_yticks(range(10))
        ax.set_yticklabels(rows, fontweight="bold")
        ax.set_xticks(np.arange(-0.5, 10, 1), minor=True)
        ax.set_yticks(np.arange(-0.5, 10, 1), minor=True)
        ax.grid(which="minor", color="#0F172A", linestyle="-", linewidth=0.6, alpha=0.35)
        ax.tick_params(which="minor", bottom=False, left=False)

        vmax = grid.max()
        for y in range(10):
            for x in range(10):
                if (x, y) in hits:
                    rect = patches.Rectangle((x - 0.5, y - 0.5), 1, 1, facecolor="#DC2626", edgecolor="#7F1D1D", linewidth=1.2)
                    ax.add_patch(rect)
                    ax.text(x, y, "✕", ha="center", va="center", color="white", fontweight="bold", fontsize=12)
                elif (x, y) in misses:
                    rect = patches.Rectangle((x - 0.5, y - 0.5), 1, 1, facecolor="#64748B", edgecolor="#334155", linewidth=0.8)
                    ax.add_patch(rect)
                    ax.text(x, y, "•", ha="center", va="center", color="white", fontweight="bold", fontsize=13)
                else:
                    val = grid[y, x]
                    txt_color = "white" if val > vmax * 0.58 else "#0F172A"
                    ax.text(x, y, f"{val:.1f}", ha="center", va="center", color=txt_color, fontsize=7.5)

        cbar = fig.colorbar(im, ax=ax, fraction=0.046, pad=0.04)
        cbar.set_label("Hücre Olasılık Payı (%)", fontsize=9)

    fig.suptitle("AI-2 Olasılık Yoğunluğu Haritası (10×10 Tahta, 5-4-3-3-2 Filosu)", fontweight="bold", fontsize=13, y=0.99)
    fig.tight_layout()
    fig.savefig(FIG_DIR / "fig2_probability_heatmap.png")
    plt.close(fig)


def plot_fig3_ability_win_rates(tablo2_rows: list[dict]) -> None:
    fig, ax = plt.subplots(figsize=(9.2, 4.6))

    labels = [r["label"] for r in tablo2_rows]
    win_pcts = [r["win_a_pct"] for r in tablo2_rows]
    ci_pcts = [r["ci95_pct"] for r in tablo2_rows]
    p_vals = [r["p_val_a"] for r in tablo2_rows]
    net_eqs = [r["net_eq_str"] for r in tablo2_rows]

    y_pos = np.arange(len(labels))
    colors = ["#0284C7" if p < 0.05 else "#64748B" for p in p_vals]

    ax.axvline(50.0, color="#DC2626", linestyle="--", linewidth=1.4, label="Tam Denge (%50)")
    ax.errorbar(
        win_pcts,
        y_pos,
        xerr=ci_pcts,
        fmt="o",
        ecolor="#334155",
        elinewidth=2.0,
        capsize=5,
        markersize=8,
        color="#0F172A",
        zorder=4,
    )
    for idx, (x, y, c, p, net_s) in enumerate(zip(win_pcts, y_pos, colors, p_vals, net_eqs)):
        ax.scatter([x], [y], color=c, s=85, zorder=5)
        sig_tag = f"p = {format_p_value(p)}" + (" *" if p < 0.05 else " (a.d.)")
        note = f"  {x:.2f}%  |  Net: {net_s}  |  {sig_tag}"
        ax.text(x + ci_pcts[idx] + 0.15, y, note, va="center", ha="left", fontsize=8.8, color="#0F172A")

    ax.set_yticks(y_pos)
    ax.set_yticklabels(labels, fontweight="bold")
    ax.invert_yaxis()
    ax.set_xlim(47.8, 59.5)
    ax.set_xlabel("A Tarafının Kazanma Oranı (%) — %95 Güven Aralığı ile")
    ax.set_title("Tablo 2: Yeteneklerin Kazanma Oranına Etkisi ve Net Atış Eşdeğeri (n = 10.000 Ayna Maç)")
    ax.grid(True, axis="x")
    ax.legend(loc="lower right", fontsize=9)

    fig.tight_layout()
    fig.savefig(FIG_DIR / "fig3_ability_win_rates.png")
    plt.close(fig)


def plot_fig4_budget_comparison(budget_df: pd.DataFrame, chance_expected_dev: float) -> None:
    fig, ax = plt.subplots(figsize=(8.8, 4.8))

    modes = [
        ("EsitHak", "Eşit Hak Sayısı (3 Hak)", "#F59E0B"),
        ("EsitButce", "Eşit Puan Bütçesi (4p)", "#0284C7"),
    ]

    x_positions = [0, 1]
    rng = np.random.default_rng(42)

    for idx, (mode_key, mode_label, color) in enumerate(modes):
        sub = budget_df[budget_df["mode"] == mode_key]["abs_dev_pct"].to_numpy(dtype=float)
        mean_val = float(np.mean(sub))
        jitter = rng.uniform(-0.12, 0.12, size=len(sub))

        ax.bar(idx, mean_val, width=0.45, color=color, alpha=0.28, edgecolor=color, linewidth=1.6)
        ax.scatter(np.full(len(sub), idx) + jitter, sub, color=color, edgecolor="#0F172A", linewidth=0.6, s=48, zorder=4, label=f"{mode_label} (Ort: {mean_val:.2f} p)")
        ax.text(idx, mean_val + 0.25, f"Ort: {mean_val:.2f} p", ha="center", va="bottom", fontweight="bold", fontsize=10, color="#0F172A")

    # 2000 macta %95 anlamlilik siniri (~2.19 puan) ve saf sans beklenen ortalama sapma (~0.89 puan)
    ci95_threshold = 1.96 * math.sqrt(0.25 / 2000.0) * 100.0
    ax.axhline(chance_expected_dev, color="#16A34A", linestyle="--", linewidth=1.5, label=f"Saf Şans Beklenen Ort. Sapma (~{chance_expected_dev:.2f} p)")
    ax.axhline(ci95_threshold, color="#DC2626", linestyle=":", linewidth=1.5, label=f"%95 İstatistiksel Sapma Sınırı ({ci95_threshold:.2f} p)")

    ax.set_xticks(x_positions)
    ax.set_xticklabels([m[1] for m in modes], fontweight="bold", fontsize=10.5)
    ax.set_ylabel("|Kazanma Oranı − %50| (Yüzde Puan)")
    ax.set_title("Tablo 3: 20 Rastgele Set Çiftinde Dengeden Sapma Dağılımı (2.000 Maç/Çift)")
    ax.set_ylim(0, max(float(budget_df["abs_dev_pct"].max()) + 1.5, 10.0))
    ax.grid(True, axis="y")
    ax.legend(loc="upper right", fontsize=8.8)

    fig.tight_layout()
    fig.savefig(FIG_DIR / "fig4_budget_comparison.png")
    plt.close(fig)


def main() -> None:
    setup_matplotlib_style()
    FIG_DIR.mkdir(parents=True, exist_ok=True)
    report_lines: list[str] = []

    def log(line: str = "") -> None:
        print(line)
        report_lines.append(line)

    log("=" * 78)
    log("MASTERS OF WAR · TEZ ISTATISTIKSEL ANALIZ VE SAGLAMA RAPORU")
    log("=" * 78)

    # ------------------------------------------------------------------
    # 1. TABLO 1 + ILK OYNAYAN AVANTAJI ANALITIK SAGLAMASI
    # ------------------------------------------------------------------
    sp_path = DATA_DIR / "h5_single_player_turns.csv"
    sp_df = read_csv_safe(sp_path)
    log(f"\n[1] TABLO 1 · Tek Oyunculu Tur Dagilimi ({sp_path.name}, n={len(sp_df):,})")
    log(f"    Sutunlar: {list(sp_df.columns)}")

    # Ilk sutun mac/seed indeksi, sonraki 3 sutun AI-0, AI-1, AI-2
    ai0_turns = sp_df.iloc[:, 1].to_numpy(dtype=float)
    ai1_turns = sp_df.iloc[:, 2].to_numpy(dtype=float)
    ai2_turns = sp_df.iloc[:, 3].to_numpy(dtype=float)

    for name, arr in [("AI-0 (Rastgele)", ai0_turns), ("AI-1 (Avla/Hedefle)", ai1_turns), ("AI-2 (Olasilik)", ai2_turns)]:
        log(f"    {name:<22} | Ort: {np.mean(arr):6.2f} | Medyan: {np.median(arr):5.1f} | P95: {np.percentile(arr, 95):5.1f} | Std: {np.std(arr, ddof=1):5.2f}")

    p_tie_h5 = compute_tie_probability(ai2_turns)
    pred_first_win_h5 = 0.5 + p_tie_h5 / 2.0

    # H6 single player baseline (AI-2) ile capraz dogrulama
    ab_sp_df = read_csv_safe(DATA_DIR / "h6_single_player_abilities.csv")
    base_sp = ab_sp_df["turns_base"].to_numpy(dtype=float)
    sonar_sp = ab_sp_df["turns_sonar"].to_numpy(dtype=float)
    heavy_sp = ab_sp_df["turns_heavy"].to_numpy(dtype=float)
    shield_sp = ab_sp_df["turns_shield"].to_numpy(dtype=float)

    p_tie_h6 = compute_tie_probability(base_sp)
    pred_first_win_h6 = 0.5 + p_tie_h6 / 2.0

    log("\n    --- Ilk Oynayan Avantaji Analitik Saglamasi (Danisman Madde 2) ---")
    log(f"    Tablo 1 (h5 AI-2): P(ayni turda bitirme) = {p_tie_h5 * 100:.2f}% -> Beklenen ilk oyuncu kazanma = 1/2 + P/2 = {pred_first_win_h5 * 100:.2f}%")
    log(f"    Tablo 2 (h6 base): P(ayni turda bitirme) = {p_tie_h6 * 100:.2f}% -> Beklenen ilk oyuncu kazanma = 1/2 + P/2 = {pred_first_win_h6 * 100:.2f}%")

    # ------------------------------------------------------------------
    # 2. TABLO 2 · BINOM P-DEGERLERI & NET ATIS ESDEGERI
    # ------------------------------------------------------------------
    eq_sonar, ci_sonar = paired_diff_ci95(base_sp, sonar_sp)
    eq_heavy, ci_heavy = paired_diff_ci95(base_sp, heavy_sp)
    eq_shield_gross, ci_shield = paired_diff_ci95(shield_sp, base_sp)
    eq_shield_net = eq_shield_gross - 1.0  # Kalkan 1 sira harcadigi icin net = brut - 1

    mirror_specs = [
        ("Yok (taban çizgisi)", "h6_mirror_baseline.csv", "0", None),
        ("Sonar (2 hak)", "h6_mirror_sonar.csv", f"{eq_sonar:+.2f} ± {ci_sonar:.2f}", eq_sonar),
        ("Ağır Saldırı (1 hak)", "h6_mirror_heavy.csv", f"{eq_heavy:+.2f} ± {ci_heavy:.2f}", eq_heavy),
        ("Kalkan (1 hak, net)", "h6_mirror_shield.csv", f"{eq_shield_net:+.2f} ± {ci_shield:.2f}", eq_shield_net),
        ("Tam set ↔ tam set", "h6_mirror_fullset.csv", "—", None),
    ]

    log("\n[2] TABLO 2 · Yetenek Degeri, Net Atis Esdegeri ve Binom p-Degerleri (n = 10.000)")
    log(f"    Not: Kalkan brut geciktirme = +{eq_shield_gross:.2f} +/- {ci_shield:.2f} atis -> 1 sira harcadigi icin NET = {eq_shield_net:+.2f} atis")
    log("-" * 116)
    log(f"{'A Yetenekleri (B de yok)':<24} | {'Net Atis Esd.':>16} | {'A Kazanma (+/-GA)':>19} | {'Binom p (A)':>12} | {'Ort.Tur':>7} | {'Ilk Oyuncu':>10} | {'Binom p (Ilk)':>13}")
    log("-" * 116)

    tablo2_rows: list[dict] = []
    for label, filename, net_str, net_val in mirror_specs:
        mdf = read_csv_safe(DATA_DIR / filename)
        n = len(mdf)
        wins_a = int((mdf["winner"] == "A").sum())
        p_a = wins_a / n
        ci_a = 1.96 * math.sqrt(p_a * (1.0 - p_a) / n)
        pval_a = float(binomtest(wins_a, n, 0.5, alternative="two-sided").pvalue)

        # first_player: 0 -> A basladi, 1 -> B basladi
        first_wins = int((((mdf["first_player"] == 0) & (mdf["winner"] == "A")) |
                          ((mdf["first_player"] == 1) & (mdf["winner"] == "B"))).sum())
        p_first = first_wins / n
        pval_first = float(binomtest(first_wins, n, 0.5, alternative="two-sided").pvalue)
        mean_turns = float(mdf["turns"].mean())

        log(
            f"{label:<24} | {net_str:>16} | {p_a * 100:6.2f}% ± {ci_a * 100:4.2f}% | "
            f"{format_p_value(pval_a):>12} | {mean_turns:7.2f} | {p_first * 100:9.2f}% | {format_p_value(pval_first):>13}"
        )

        tablo2_rows.append({
            "label": label,
            "net_eq_str": net_str,
            "net_val": net_val,
            "win_a_pct": p_a * 100.0,
            "ci95_pct": ci_a * 100.0,
            "p_val_a": pval_a,
            "first_win_pct": p_first * 100.0,
            "p_val_first": pval_first,
        })

    log("-" * 116)

    # "1 net atis ~ 3 puan kazanma orani" kontrolu
    sonar_gain = tablo2_rows[1]["win_a_pct"] - 50.0
    heavy_gain = tablo2_rows[2]["win_a_pct"] - 50.0
    log("\n    --- 1 Net Atis -> Kazanma Orani Donusumu (Danisman Madde 3) ---")
    log(f"    Sonar        : +{sonar_gain:.2f} puan / {eq_sonar:.2f} net atis = {sonar_gain / eq_sonar:.2f} puan / net atis")
    log(f"    Agir Saldiri : +{heavy_gain:.2f} puan / {eq_heavy:.2f} net atis = {heavy_gain / eq_heavy:.2f} puan / net atis")

    # ------------------------------------------------------------------
    # 3. TABLO 3 · PUAN BUTCESI & SAF SANS REFERANSI
    # ------------------------------------------------------------------
    budget_df = read_csv_safe(DATA_DIR / "h6_budget_comparison.csv")
    chance_expected_dev = math.sqrt(2.0 / math.pi) * math.sqrt(0.25 / 2000.0) * 100.0

    log("\n[3] TABLO 3 · Puan Butcesi Denge Deneyi (20 Cift x 2.000 Mac)")
    log(f"    Saf sansla beklenen ortalama |Kazanma - %50| (n=2000): {chance_expected_dev:.2f} puan")
    for mode_key, mode_title in [("EsitHak", "Esit hak sayisi (3 hak)"), ("EsitButce", "Esit puan butcesi (4p)")]:
        sub = budget_df[budget_df["mode"] == mode_key]
        mean_dev = float(sub["abs_dev_pct"].mean())
        wr_pct = sub["win_rate_a"].apply(lambda w: w * 100.0 if w <= 1.0 else w)
        max_wr = float(wr_pct.apply(lambda w: max(w, 100.0 - w)).max())
        sig_cnt = int(sub["significant_95"].sum())
        log(f"    {mode_title:<26} | Ort. Sapma: {mean_dev:.2f} p | En Dengesiz: {max_wr:.2f}% | Anlamli Sapan: {sig_cnt} / {len(sub)}")

    # ------------------------------------------------------------------
    # 4. GRAFIKLERI URET
    # ------------------------------------------------------------------
    plot_fig1_ai_distributions(ai0_turns, ai1_turns, ai2_turns)
    plot_fig2_probability_heatmap()
    plot_fig3_ability_win_rates(tablo2_rows)
    plot_fig4_budget_comparison(budget_df, chance_expected_dev)

    SUMMARY_PATH.write_text("\n".join(report_lines) + "\n", encoding="utf-8")
    log(f"\n[OK] Ozet rapor kaydedildi : {SUMMARY_PATH}")
    log(f"[OK] 4 grafik kaydedildi   : {FIG_DIR}")


if __name__ == "__main__":
    main()