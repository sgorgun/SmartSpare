## The final test on the test origins 7-8 (pre-registered, ML_REPORT 3.1)

7219 series; paired bootstrap over series, 10,000 resamples, seed 2026, 95 % percentile intervals. Δ₁ = per-series choice − best single method of the class (mean test RMSSE); negative favours the per-series choice.

Best single method per class on validation (classes as of origin 1): SMOOTH TsbFastTree, ERRATIC TsbFastTree, INTERMITTENT TsbFastTree, LUMPY TsbFastTree; no history: TsbFastTree.

### Verdicts (primary: weeks 102-103 not scored, single method by the class as of origin 7)

| Hypothesis | Group | Estimate [95 %] | Clean weeks [95 %] | Without the exclusion [95 %] | Verdict |
|---|---|---|---|---|---|
| H1 (primary) | All classes (n = 7117) | -0.0017 [-0.0036, +0.0005] | -0.0067 [-0.0092, -0.0040] | -0.0001 [-0.0020, +0.0020] | Inconclusive |
| H1a | INTERMITTENT (n = 5287) | -0.0026 [-0.0046, -0.0003] | -0.0067 [-0.0093, -0.0038] | -0.0010 [-0.0029, +0.0012] | Supported |
| H1a | LUMPY (n = 1764) | +0.0006 [-0.0039, +0.0061] | -0.0071 [-0.0132, -0.0002] | +0.0022 [-0.0023, +0.0076] | Inconclusive |
| H1b | ML-served (n = 4190) | -0.0048 [-0.0055, -0.0042] | -0.0108 [-0.0120, -0.0096] | -0.0030 [-0.0036, -0.0024] | Supported |
| H2 | INTERMITTENT (n = 5287) | vs TSB +0.0389 [+0.0339, +0.0441]; vs SES +0.0576 [+0.0483, +0.0685] | | vs TSB +0.0527 [+0.0477, +0.0578]; vs SES +0.0714 [+0.0621, +0.0823] | Contradicted |
| H2a | INTERMITTENT (n = 5287) | test bias -0.167, reference -0.259 ± 0.10 | | -0.164 | Supported |
| H2 | LUMPY (n = 1764) | vs TSB -0.0308 [-0.0383, -0.0237]; vs SES -0.0169 [-0.0317, -0.0034] | | vs TSB -0.0471 [-0.0545, -0.0400]; vs SES -0.0331 [-0.0480, -0.0197] | Supported |
| H2a | LUMPY (n = 1764) | test bias +0.044, reference -0.018 ± 0.10 | | +0.034 | Supported |
| H2 (overall) | INTERMITTENT and LUMPY | | | | Contradicted |

No history at origin 7 (beside Δ₁, not in it): 27 series, Δ₁ 0.0000 [0.0000, 0.0000].

### Primary weeks (102-103 not scored), single method by the class as of origin 7

Series per class as of origin 7: SMOOTH 50, ERRATIC 16, INTERMITTENT 5287, LUMPY 1764; no history 102; left out without a score 75.

| Group | Series | Choice RMSSE | Single RMSSE | Δ₁ | 95 % interval |
|---|---:|---:|---:|---:|---|
| All classes | 7117 | 0.5807 | 0.5824 | -0.0017 | [-0.0036, +0.0005] |
| SMOOTH | 50 | 0.4914 | 0.4823 | +0.0091 | [0.0000, +0.0212] |
| ERRATIC | 16 | 0.5765 | 0.5685 | +0.0080 | [-0.0063, +0.0231] |
| INTERMITTENT | 5287 | 0.5867 | 0.5893 | -0.0026 | [-0.0046, -0.0003] |
| LUMPY | 1764 | 0.5654 | 0.5647 | +0.0006 | [-0.0039, +0.0061] |
| ML-served | 4190 | 0.6085 | 0.6133 | -0.0048 | [-0.0055, -0.0042] |
| No history | 27 | 0.0632 | 0.0632 | 0.0000 | [0.0000, 0.0000] |

| Class | Series | Bias (mean) | Bias (TSB) | Bias (SES) | Δ₂ vs TSB [95 %] | Δ₂ vs SES [95 %] | H2a reference |
|---|---:|---:|---:|---:|---|---|---:|
| SMOOTH | 50 | +0.120 | +0.117 | +0.180 | +0.0038 [-0.0239, +0.0297] | -0.0594 [-0.1010, -0.0180] | - |
| ERRATIC | 16 | +0.226 | +0.269 | +0.289 | -0.0424 [-0.0901, +0.0033] | -0.0626 [-0.1306, -0.0005] | - |
| INTERMITTENT | 5287 | -0.167 | -0.128 | -0.109 | +0.0389 [+0.0339, +0.0441] | +0.0576 [+0.0483, +0.0685] | -0.259 |
| LUMPY | 1764 | +0.044 | +0.075 | +0.061 | -0.0308 [-0.0383, -0.0237] | -0.0169 [-0.0317, -0.0034] | -0.018 |

### Clean weeks 96-101, single method by the class as of origin 7

Series per class as of origin 7: SMOOTH 50, ERRATIC 16, INTERMITTENT 5287, LUMPY 1764; no history 102; left out without a score 75.

| Group | Series | Choice RMSSE | Single RMSSE | Δ₁ | 95 % interval |
|---|---:|---:|---:|---:|---|
| All classes | 7117 | 0.4474 | 0.4540 | -0.0067 | [-0.0092, -0.0040] |
| SMOOTH | 50 | 0.4874 | 0.4812 | +0.0061 | [-0.0019, +0.0157] |
| ERRATIC | 16 | 0.5881 | 0.5816 | +0.0065 | [-0.0127, +0.0279] |
| INTERMITTENT | 5287 | 0.4428 | 0.4494 | -0.0067 | [-0.0093, -0.0038] |
| LUMPY | 1764 | 0.4587 | 0.4659 | -0.0071 | [-0.0132, -0.0002] |
| ML-served | 4190 | 0.4495 | 0.4603 | -0.0108 | [-0.0120, -0.0096] |
| No history | 27 | 0.0099 | 0.0099 | 0.0000 | [0.0000, 0.0000] |

### Every test week (sensitivity), single method by the class as of origin 7

Series per class as of origin 7: SMOOTH 50, ERRATIC 16, INTERMITTENT 5287, LUMPY 1764; no history 102; left out without a score 75.

| Group | Series | Choice RMSSE | Single RMSSE | Δ₁ | 95 % interval |
|---|---:|---:|---:|---:|---|
| All classes | 7117 | 0.5837 | 0.5838 | -0.0001 | [-0.0020, +0.0020] |
| SMOOTH | 50 | 0.5275 | 0.5186 | +0.0088 | [+0.0004, +0.0202] |
| ERRATIC | 16 | 0.6068 | 0.5967 | +0.0101 | [-0.0053, +0.0267] |
| INTERMITTENT | 5287 | 0.5887 | 0.5896 | -0.0010 | [-0.0029, +0.0012] |
| LUMPY | 1764 | 0.5701 | 0.5679 | +0.0022 | [-0.0023, +0.0076] |
| ML-served | 4190 | 0.6121 | 0.6151 | -0.0030 | [-0.0036, -0.0024] |
| No history | 27 | 0.0581 | 0.0581 | 0.0000 | [0.0000, 0.0000] |

| Class | Series | Bias (mean) | Bias (TSB) | Bias (SES) | Δ₂ vs TSB [95 %] | Δ₂ vs SES [95 %] | H2a reference |
|---|---:|---:|---:|---:|---|---|---:|
| SMOOTH | 50 | +0.075 | +0.091 | +0.154 | -0.0155 [-0.0419, +0.0092] | -0.0787 [-0.1186, -0.0382] | - |
| ERRATIC | 16 | +0.196 | +0.250 | +0.270 | -0.0544 [-0.1010, -0.0096] | -0.0746 [-0.1419, -0.0132] | - |
| INTERMITTENT | 5287 | -0.164 | -0.111 | -0.093 | +0.0527 [+0.0477, +0.0578] | +0.0714 [+0.0621, +0.0823] | -0.259 |
| LUMPY | 1764 | +0.034 | +0.081 | +0.067 | -0.0471 [-0.0545, -0.0400] | -0.0331 [-0.0480, -0.0197] | -0.018 |

### Primary weeks (102-103 not scored), single method by the class as of origin 1 (sensitivity)

Series per class as of origin 7: SMOOTH 50, ERRATIC 16, INTERMITTENT 5287, LUMPY 1764; no history 102; left out without a score 75.

| Group | Series | Choice RMSSE | Single RMSSE | Δ₁ | 95 % interval |
|---|---:|---:|---:|---:|---|
| All classes | 7117 | 0.5807 | 0.5824 | -0.0017 | [-0.0036, +0.0005] |
| SMOOTH | 50 | 0.4914 | 0.4823 | +0.0091 | [0.0000, +0.0212] |
| ERRATIC | 16 | 0.5765 | 0.5685 | +0.0080 | [-0.0063, +0.0231] |
| INTERMITTENT | 5287 | 0.5867 | 0.5893 | -0.0026 | [-0.0046, -0.0003] |
| LUMPY | 1764 | 0.5654 | 0.5647 | +0.0006 | [-0.0039, +0.0061] |
| ML-served | 4190 | 0.6085 | 0.6133 | -0.0048 | [-0.0055, -0.0042] |
| No history | 27 | 0.0632 | 0.0632 | 0.0000 | [0.0000, 0.0000] |

### Clean weeks 96-101, single method by the class as of origin 1 (sensitivity)

Series per class as of origin 7: SMOOTH 50, ERRATIC 16, INTERMITTENT 5287, LUMPY 1764; no history 102; left out without a score 75.

| Group | Series | Choice RMSSE | Single RMSSE | Δ₁ | 95 % interval |
|---|---:|---:|---:|---:|---|
| All classes | 7117 | 0.4474 | 0.4540 | -0.0067 | [-0.0092, -0.0040] |
| SMOOTH | 50 | 0.4874 | 0.4812 | +0.0061 | [-0.0019, +0.0157] |
| ERRATIC | 16 | 0.5881 | 0.5816 | +0.0065 | [-0.0127, +0.0279] |
| INTERMITTENT | 5287 | 0.4428 | 0.4494 | -0.0067 | [-0.0093, -0.0038] |
| LUMPY | 1764 | 0.4587 | 0.4659 | -0.0071 | [-0.0132, -0.0002] |
| ML-served | 4190 | 0.4495 | 0.4603 | -0.0108 | [-0.0120, -0.0096] |
| No history | 27 | 0.0099 | 0.0099 | 0.0000 | [0.0000, 0.0000] |

### Every test week (sensitivity), single method by the class as of origin 1 (sensitivity)

Series per class as of origin 7: SMOOTH 50, ERRATIC 16, INTERMITTENT 5287, LUMPY 1764; no history 102; left out without a score 75.

| Group | Series | Choice RMSSE | Single RMSSE | Δ₁ | 95 % interval |
|---|---:|---:|---:|---:|---|
| All classes | 7117 | 0.5837 | 0.5838 | -0.0001 | [-0.0020, +0.0020] |
| SMOOTH | 50 | 0.5275 | 0.5186 | +0.0088 | [+0.0004, +0.0202] |
| ERRATIC | 16 | 0.6068 | 0.5967 | +0.0101 | [-0.0053, +0.0267] |
| INTERMITTENT | 5287 | 0.5887 | 0.5896 | -0.0010 | [-0.0029, +0.0012] |
| LUMPY | 1764 | 0.5701 | 0.5679 | +0.0022 | [-0.0023, +0.0076] |
| ML-served | 4190 | 0.6121 | 0.6151 | -0.0030 | [-0.0036, -0.0024] |
| No history | 27 | 0.0581 | 0.0581 | 0.0000 | [0.0000, 0.0000] |
