using System;
using UnityEngine;
using RealFuels.TechLevels;
using KSP.Localization;

namespace RealFuels
{
    /// <summary>
    /// Handles tech level calculations, validation, and UI for ModuleEngineConfigs.
    /// Extracted to separate concerns and improve maintainability.
    /// </summary>
    public class EngineConfigTechLevels
    {
        private readonly ModuleEngineConfigsBase _module;

        public EngineConfigTechLevels(ModuleEngineConfigsBase module)
        {
            _module = module;
        }

        #region Tech Level Validation

        /// <summary>
        /// Checks if a configuration is unlocked (entry cost paid).
        /// </summary>
        public static bool UnlockedConfig(ConfigNode config, Part p)
        {
            if (config == null)
                return false;
            if (!config.HasValue("name"))
                return false;
            if (EntryCostManager.Instance != null && HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode != Game.Modes.SANDBOX)
                return EntryCostManager.Instance.ConfigUnlocked((RFSettings.Instance.usePartNameInConfigUnlock ? Utilities.GetPartName(p) : string.Empty) + config.GetValue("name"));
            return true;
        }

        /// <summary>
        /// Checks if a configuration can be used (tech requirement met).
        /// </summary>
        public static bool CanConfig(ConfigNode config)
        {
            if (config == null)
                return false;
            if (!config.HasValue("techRequired") || HighLogic.CurrentGame == null)
                return true;
            if (HighLogic.CurrentGame.Mode == Game.Modes.SANDBOX || ResearchAndDevelopment.GetTechnologyState(config.GetValue("techRequired")) == RDTech.State.Available)
                return true;
            return false;
        }

        /// <summary>
        /// Checks if a tech level is unlocked (entry cost paid).
        /// </summary>
        public static bool UnlockedTL(string tlName, int newTL)
        {
            return !TechLevelPurchasesRequired || EntryCostManager.Instance.TLUnlocked(tlName) >= newTL;
        }

        internal static bool TechLevelPurchasesRequired =>
            EntryCostManager.Instance != null && HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode != Game.Modes.SANDBOX;

        internal int GetUsablePurchasedTechLevel(ConfigNode config)
        {
            string tlName = Utilities.GetPartName(_module.part) + config.GetValue("name");
            int highest = EntryCostManager.Instance.TLUnlocked(tlName);
            int lowest = Math.Max(0, _module.minTechLevel);
            if (highest < 0)
                highest = Math.Max(lowest, _module.origTechLevel);
            if (_module.maxTechLevel >= 0)
                highest = Math.Min(highest, _module.maxTechLevel);

            int current = _module.techLevel;
            if (current >= lowest && current <= highest && TechLevel.CanTL(config, _module.techNodes, _module.engineType, current))
                return current;

            for (int tl = highest; tl >= lowest; --tl)
            {
                if (TechLevel.CanTL(config, _module.techNodes, _module.engineType, tl))
                    return tl;
            }
            return -1;
        }

        #endregion

        #region Tech Level Calculations

        /// <summary>
        /// Calculates thrust multiplier based on tech level difference.
        /// </summary>
        public double ThrustTL(ConfigNode cfg = null) => ThrustTL(cfg ?? _module.config, _module.techLevel);

        private double ThrustTL(ConfigNode cfg, int techLevel)
        {
            if (techLevel != -1 && !_module.engineType.Contains("S"))
            {
                TechLevel oldTL = new TechLevel(), newTL = new TechLevel();
                if (oldTL.Load(cfg, _module.techNodes, _module.engineType, _module.origTechLevel) &&
                    newTL.Load(cfg, _module.techNodes, _module.engineType, techLevel))
                    return newTL.Thrust(oldTL);
            }
            return 1;
        }

        /// <summary>
        /// Applies tech level thrust multiplier to a float value.
        /// </summary>
        public float ThrustTL(float thrust, ConfigNode cfg = null) =>
            ThrustTL(thrust, cfg ?? _module.config, _module.techLevel);

        private float ThrustTL(float thrust, ConfigNode cfg, int techLevel)
        {
            return (float)Math.Round(thrust * ThrustTL(cfg, techLevel), 6);
        }

        /// <summary>
        /// Applies tech level thrust multiplier to a string value.
        /// </summary>
        public float ThrustTL(string thrust, ConfigNode cfg = null)
        {
            float.TryParse(thrust, out float tmp);
            return ThrustTL(tmp, cfg);
        }

        internal static FloatCurve GetTechLevelIspCurve(ConfigNode config, TechLevel techLevel)
        {
            if (!config.HasValue("IspSL") || !config.HasValue("IspV"))
                return null;

            float.TryParse(config.GetValue("IspSL"), out float ispSL);
            float.TryParse(config.GetValue("IspV"), out float ispV);
            return Utilities.Mod(techLevel.AtmosphereCurve, ispSL, ispV);
        }

        /// <summary>
        /// Calculates mass multiplier based on tech level difference.
        /// </summary>
        public double MassTL(ConfigNode cfg = null)
        {
            if (_module.techLevel != -1)
            {
                TechLevel oldTL = new TechLevel(), newTL = new TechLevel();
                if (oldTL.Load(cfg ?? _module.config, _module.techNodes, _module.engineType, _module.origTechLevel) &&
                    newTL.Load(cfg ?? _module.config, _module.techNodes, _module.engineType, _module.techLevel))
                    return newTL.Mass(oldTL, _module.engineType.Contains("S"));
            }
            return 1;
        }

        /// <summary>
        /// Applies tech level mass multiplier to a float value.
        /// </summary>
        public float MassTL(float mass)
        {
            return (float)Math.Round(mass * MassTL(), 6);
        }

        /// <summary>
        /// Calculates cost adjusted for tech level.
        /// </summary>
        public float CostTL(float cost, ConfigNode cfg = null)
        {
            TechLevel cTL = new TechLevel();
            TechLevel oTL = new TechLevel();
            if (cTL.Load(cfg, _module.techNodes, _module.engineType, _module.techLevel) &&
                oTL.Load(cfg, _module.techNodes, _module.engineType, _module.origTechLevel) &&
                _module.part.partInfo != null)
            {
                // Bit of a dance: we have to figure out the total cost of the part, but doing so
                // also depends on us. So we zero out our contribution first
                // and then restore configCost.
                float oldCC = _module.configCost;
                _module.configCost = 0f;
                float totalCost = _module.part.partInfo.cost + _module.part.GetModuleCosts(_module.part.partInfo.cost);
                _module.configCost = oldCC;
                cost = (totalCost + cost) * (cTL.CostMult / oTL.CostMult) - totalCost;
            }

            return cost;
        }

        /// <summary>
        /// Resolves ignition count based on tech level (supports negative values like -1 for TL-based).
        /// </summary>
        public int ConfigIgnitions(int ignitions)
        {
            if (ignitions < 0)
            {
                ignitions = _module.techLevel + ignitions;
                if (ignitions < 1)
                    ignitions = 1;
            }
            else if (ignitions == 0 && !_module.literalZeroIgnitions)
                ignitions = -1;
            return ignitions;
        }

        #endregion

        #region Tech Level UI

        private enum TLBadgeState { Past, Current, FreeUpgrade, Purchasable, Locked }

        /// <summary>
        /// Compact +/− selector strip. Used when the reliability chart is also visible.
        /// </summary>
        public void DrawTechLevelSelector()
        {
            if (_module.techLevel == -1) return;
            string tlName = Utilities.GetPartName(_module.part) + _module.configuration;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{Localizer.GetStringByTag("#RF_Engine_TechLevel")}: ");
            DrawTechLevelButtons(tlName);
            GUILayout.EndHorizontal();
        }

        /// <summary>
        /// Expanded badge-track panel. Replaces the chart area for engines with no
        /// reliability data (e.g. RCS). Shows the full TL range, a preview of the
        /// next upgrade, and the +/− navigation buttons.
        /// </summary>
        public void DrawTechLevelPanel(float panelWidth)
        {
            if (_module.techLevel == -1) return;

            int minTL = _module.minTechLevel;
            int maxTL = _module.maxTechLevel;
            int currentTL = _module.techLevel;
            int count = maxTL - minTL + 1;
            if (count <= 0) { DrawTechLevelSelector(); return; }

            string tlName = Utilities.GetPartName(_module.part) + _module.configuration;
            int nextTL = currentTL + 1;
            // The active config already has the current TL applied. Preview from the source that SetConfiguration will load.
            ConfigNode switchConfig = _module.GetTechLevelUpgradeConfig();
            bool canUpgrade = nextTL >= minTL && nextTL <= maxTL && CanSelectTechLevel(switchConfig, nextTL);
            int unlockedTL = TechLevelPurchasesRequired ? EntryCostManager.Instance.TLUnlocked(tlName) : maxTL;
            double entryCost = unlockedTL < maxTL ? EntryCostManager.Instance.TLEntryCost(tlName) : 0d;
            double scienceCost = unlockedTL < maxTL ? EntryCostManager.Instance.TLSciEntryCost(tlName) : 0d;

            // ── Gather per-level state ─────────────────────────────────────────────
            var states = new TLBadgeState[count];
            var costLabels = new string[count];
            var techLabels = new string[count]; // tooltip text for locked levels
            int bestAvailTL = currentTL;

            for (int i = 0; i < count; i++)
            {
                int tl = minTL + i;
                costLabels[i] = string.Empty;
                techLabels[i] = string.Empty;

                if (tl < currentTL)
                {
                    states[i] = TLBadgeState.Past;
                }
                else if (tl == currentTL)
                {
                    states[i] = TLBadgeState.Current;
                }
                else if (!TechLevel.CanTL(_module.config, _module.techNodes, _module.engineType, tl))
                {
                    states[i] = TLBadgeState.Locked;
                    // Retrieve the tech requirement for the tooltip
                    var tlObj = new TechLevel();
                    if (tlObj.Load(_module.config, _module.techNodes, _module.engineType, tl)
                        && !string.IsNullOrEmpty(tlObj.TechRequired))
                    {
                        string techId = tlObj.TechRequired;
                        if (!ModuleEngineConfigsBase.techNameToTitle.TryGetValue(techId, out string techTitle))
                            techTitle = techId;
                        // The editor draws [BTN] tooltips near the cursor.
                        techLabels[i] = $"[BTN]Requires: {techTitle}";
                    }
                }
                else
                {
                    bestAvailTL = tl;
                    double tlIncrMult = (double)(tl - _module.origTechLevel);
                    if (tl <= unlockedTL)
                    {
                        states[i] = TLBadgeState.FreeUpgrade;
                    }
                    else
                    {
                        double cost = entryCost * tlIncrMult;
                        double sciCost = scienceCost * tlIncrMult;

                        if (cost <= 0d && sciCost <= 0d)
                        {
                            states[i] = TLBadgeState.FreeUpgrade;
                        }
                        else
                        {
                            states[i] = TLBadgeState.Purchasable;
                            costLabels[i] = FormatTechLevelCost(cost, sciCost);
                        }
                    }
                }
            }

            // ── Alert / confirmation banner ────────────────────────────────────────
            GUILayout.Space(8);
            Rect alertRect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
                GUILayout.Width(panelWidth), GUILayout.Height(30f));

            if (Event.current.type == EventType.Repaint)
            {
                if (bestAvailTL > currentTL)
                {
                    int bestIndex = bestAvailTL - minTL;
                    string alertText = states[bestIndex] == TLBadgeState.FreeUpgrade
                        ? $"<color=#FFD700>▲</color>  Tech Level {bestAvailTL} upgrade is available — <b>free!</b>"
                        : $"<color=#FFD700>▲</color>  Tech Level {bestAvailTL} upgrade is available — <b>{costLabels[bestIndex]}</b>";
                    GUI.color = new Color(1f, 0.6f, 0.05f, 0.18f);
                    GUI.DrawTexture(alertRect, Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.Label(alertRect, alertText, EngineConfigStyles.TLAlertBanner);
                }
                else
                {
                    GUI.color = new Color(0.2f, 0.8f, 0.4f, 0.12f);
                    GUI.DrawTexture(alertRect, Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.Label(alertRect,
                        $"<color=#66FF99>✓</color>  Tech Level {currentTL} — at maximum available level",
                        EngineConfigStyles.TLAlertBanner);
                }
            }

            GUILayout.Space(10);

            // ── Badge track ────────────────────────────────────────────────────────
            const float maxBadgeW = 78f;
            const float minConnW = 10f;
            const float maxConnW = 42f;
            const float badgeH = 52f;
            const float subLabelH = 18f;

            float badgeW = Mathf.Min(maxBadgeW, (panelWidth - 32f - (count - 1) * minConnW) / count);
            float connW = count > 1
                ? Mathf.Min(maxConnW, (panelWidth - 32f - count * badgeW) / (count - 1))
                : 0f;
            float trackW = count * badgeW + (count - 1) * connW;
            float trackAreaH = badgeH + subLabelH + 4f;

            Rect trackArea = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
                GUILayout.Width(panelWidth), GUILayout.Height(trackAreaH));

            int clickedTL = currentTL;
            bool canBuyThrough = true;
            double totalEntryCost = 0d;
            double totalScienceCost = 0d;
            float startX = trackArea.x + (trackArea.width - trackW) * 0.5f;
            float badgeY = trackArea.y;

            for (int i = 0; i < count; i++)
            {
                int tl = minTL + i;
                float bx = startX + i * (badgeW + connW);
                Rect br = new Rect(bx, badgeY, badgeW, badgeH);

                if (i < count - 1 && Event.current.type == EventType.Repaint)
                {
                    GUI.color = ConnectorColor(states[i], states[i + 1]);
                    GUI.DrawTexture(new Rect(bx + badgeW, badgeY + badgeH * 0.5f - 1f, connW, 2f),
                        Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }

                TLBadgeState state = states[i];
                bool canSelect = tl >= 0 && state != TLBadgeState.Locked &&
                    (tl == nextTL ? canUpgrade : CanSelectTechLevel(switchConfig, tl));
                bool owned = tl <= unlockedTL;
                if (!owned && tl >= 0)
                {
                    // A badge purchase goes through every unowned level up to the target.
                    // Use that same sequence for eligibility and the badge's displayed total.
                    canBuyThrough &= canSelect;
                    double multiplier = tl - _module.origTechLevel;
                    totalEntryCost += Math.Max(0d, entryCost * multiplier);
                    totalScienceCost += Math.Max(0d, scienceCost * multiplier);
                }
                bool canClick = canSelect && tl != currentTL && (owned || (tl > currentTL && canBuyThrough));
                if (DrawBadge(br, tl, state, techLabels[i], canClick))
                    clickedTL = tl;

                if (Event.current.type == EventType.Repaint)
                {
                    string subText; Color subColor;
                    switch (state)
                    {
                        case TLBadgeState.Current:
                            subText = "Active"; subColor = new Color(1f, 0.84f, 0f); break;
                        case TLBadgeState.FreeUpgrade:
                            subText = "Free"; subColor = new Color(0.4f, 1f, 0.78f); break;
                        case TLBadgeState.Purchasable:
                            subText = canClick ? FormatTechLevelCost(totalEntryCost, totalScienceCost) : costLabels[i];
                            subColor = new Color(1f, 0.72f, 0.25f); break;
                        case TLBadgeState.Locked:
                            subText = "Locked"; subColor = new Color(0.4f, 0.4f, 0.45f); break;
                        default:
                            subText = string.Empty; subColor = Color.clear; break;
                    }
                    if (!string.IsNullOrEmpty(subText))
                    {
                        GUI.contentColor = subColor;
                        GUI.Label(new Rect(bx, badgeY + badgeH + 2f, badgeW, subLabelH),
                            subText, EngineConfigStyles.TLSubLabel);
                        GUI.contentColor = Color.white;
                    }
                }
            }

            GUILayout.Space(8);

            // ── Stat comparison ────────────────────────────────────────────────────
            DrawTLStatComparison(currentTL, nextTL, canUpgrade ? switchConfig : null, panelWidth);

            GUILayout.Space(8);

            // ── +/− navigation buttons (styled for expanded panel) ─────────────────
            DrawStyledTechLevelButtons(tlName, nextTL, canUpgrade);

            GUILayout.Space(6);

            // Finish drawing the track and selector before applying the selected level.
            if (clickedTL != currentTL)
                SwitchToBadgeLevel(tlName, clickedTL, unlockedTL, entryCost, scienceCost);
        }

        // ── Private helpers ────────────────────────────────────────────────────────

        private bool CanSelectTechLevel(ConfigNode config, int tl) =>
            config != null && TechLevel.CanTL(config, _module.techNodes, _module.engineType, tl);

        private static string FormatTechLevelCost(double entryCost, double scienceCost)
        {
            string cost = entryCost > 0d ? entryCost.ToString("N0") + "√" : string.Empty;
            if (scienceCost > 0d)
                cost += (cost.Length > 0 ? "/" : string.Empty) + scienceCost.ToString("N1") + "s";
            return cost;
        }

        private void SwitchToBadgeLevel(string tlName, int targetTL, int unlockedTL, double entryCost, double scienceCost)
        {
            if (targetTL <= unlockedTL)
            {
                ApplyTechLevel(targetTL);
                return;
            }

            var manager = EntryCostManager.Instance;
            // Purchases commit one level at a time. Keep the last success if a later purchase fails.
            int reachedTL = _module.techLevel;
            for (int tl = Math.Max(0, Math.Max(_module.minTechLevel, unlockedTL + 1)); tl <= targetTL; tl++)
            {
                double multiplier = tl - _module.origTechLevel;
                if (entryCost * multiplier > 0d || scienceCost * multiplier > 0d)
                {
                    if (!manager.PurchaseTL(tlName, tl, multiplier))
                        break;
                }
                else
                {
                    manager.SetTLUnlocked(tlName, tl);
                }
                reachedTL = Math.Max(reachedTL, tl);
            }

            if (reachedTL != _module.techLevel)
                ApplyTechLevel(reachedTL);
        }

        private void ApplyTechLevel(int tl)
        {
            _module.techLevel = tl;
            _module.SetConfiguration();
            _module.UpdateSymmetryCounterparts();
            _module.MarkWindowDirty();
        }

        private bool DrawBadge(Rect rect, int level, TLBadgeState state, string tooltip, bool canClick)
        {
            const float borderW = 2.5f;
            Color borderColor, fillColor, textColor;

            switch (state)
            {
                case TLBadgeState.Current:
                    borderColor = new Color(1f, 0.84f, 0f);
                    fillColor = new Color(0.08f, 0.08f, 0.12f);
                    textColor = Color.white;
                    break;
                case TLBadgeState.Past:
                    borderColor = new Color(0.28f, 0.32f, 0.42f);
                    fillColor = new Color(0.12f, 0.14f, 0.18f);
                    textColor = new Color(0.45f, 0.50f, 0.60f);
                    break;
                case TLBadgeState.FreeUpgrade:
                    borderColor = new Color(0.25f, 0.85f, 0.62f);
                    fillColor = new Color(0.04f, 0.16f, 0.12f);
                    textColor = new Color(0.4f, 1f, 0.78f);
                    break;
                case TLBadgeState.Purchasable:
                    borderColor = new Color(1f, 0.62f, 0.08f);
                    fillColor = new Color(0.18f, 0.10f, 0.02f);
                    textColor = new Color(1f, 0.75f, 0.28f);
                    break;
                case TLBadgeState.Locked:
                default:
                    borderColor = new Color(0.22f, 0.22f, 0.26f);
                    fillColor = new Color(0.09f, 0.09f, 0.11f);
                    textColor = new Color(0.32f, 0.32f, 0.36f);
                    break;
            }

            if (Event.current.type == EventType.Repaint)
            {
                if (canClick && GUI.enabled && rect.Contains(Event.current.mousePosition))
                {
                    borderColor = state switch
                    {
                        TLBadgeState.Past => new Color(0.56f, 0.66f, 0.8f),
                        TLBadgeState.FreeUpgrade => new Color(0.52f, 1f, 0.83f),
                        TLBadgeState.Purchasable => new Color(1f, 0.78f, 0.42f),
                        _ => borderColor
                    };
                }
                GUI.color = borderColor;
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                GUI.color = fillColor;
                GUI.DrawTexture(new Rect(rect.x + borderW, rect.y + borderW,
                                         rect.width - 2f * borderW,
                                         rect.height - 2f * borderW), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.contentColor = textColor;
                GUI.Label(rect, new GUIContent(level.ToString(), tooltip), EngineConfigStyles.TLBadgeLabel);
                GUI.contentColor = Color.white;
            }
            else
            {
                // Non-repaint passes: still register the label so GUI.tooltip is set on hover
                GUI.Label(rect, new GUIContent(level.ToString(), tooltip), EngineConfigStyles.TLBadgeLabel);
            }

            return canClick && GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        private static Color ConnectorColor(TLBadgeState left, TLBadgeState right)
        {
            // Gold tint on the approach to the current badge
            if (left == TLBadgeState.Past && right == TLBadgeState.Current)
                return new Color(1f, 0.84f, 0f, 0.45f);
            // Dim for past–past or anything leading into locked
            if (left == TLBadgeState.Past || right == TLBadgeState.Locked)
                return new Color(0.26f, 0.30f, 0.38f);
            // Brighter for the segment leaving the current badge
            return new Color(0.42f, 0.44f, 0.50f);
        }

        /// <summary>
        /// Reads the vacuum and sea-level ISP for a configuration table row.
        /// </summary>
        public bool TryGetIspAtTL(ConfigNode config, int tl, out float vacIsp, out float slIsp)
        {
            vacIsp = 0f;
            slIsp  = 0f;
            if (config == null) return false;

            // ── Branch A: direct atmosphereCurve (e.g. RCS propellants like HTP) ───
            FloatCurve curve = ReadIspCurve(config);
            if (curve != null)
            {
                // Use explicit pressures: 0 = vacuum, 1 = 1 atm
                // (avoids isp.maxTime trap when a third high-pressure key is present)
                vacIsp = curve.Evaluate(0f);
                slIsp  = curve.Evaluate(1f);

                // No TL ISP scaling here.  When a config stores ISP via atmosphereCurve the
                // values are absolute (propellant-defined), not fractions of a TL base.
                // TechLevel.AtmosphereCurve also contains absolute ISP (used for thrust/mass
                // ratio calculations between TLs), NOT a ratio multiplier — multiplying the two
                // would give nonsense values like 46 000 s.  TL scaling for these engines
                // affects thrust and mass only, not ISP.
                return vacIsp > 0f;
            }

            // ── Branch B: IspV / IspSL fractions scaled by TL atmosphere curve ─────
            if (config.HasValue("IspSL") && config.HasValue("IspV"))
            {
                float.TryParse(config.GetValue("IspSL"), out slIsp);
                float.TryParse(config.GetValue("IspV"),  out vacIsp);

                if (_module.techLevel != -1)
                {
                    var tlObj = new TechLevel();
                    if (tlObj.Load(config, _module.techNodes, _module.engineType, tl) && tlObj.AtmosphereCurve != null)
                    {
                        vacIsp *= ModuleEngineConfigsBase.ispVMult  * tlObj.AtmosphereCurve.Evaluate(0);
                        slIsp  *= ModuleEngineConfigsBase.ispSLMult * tlObj.AtmosphereCurve.Evaluate(1);
                    }
                }
                return vacIsp > 0f;
            }

            return false;
        }

        private static FloatCurve ReadIspCurve(ConfigNode config)
        {
            var node = config.GetNode("atmosphereCurve");
            if (node == null)
                return null;
            var curve = new FloatCurve();
            curve.Load(node);
            return curve;
        }

        private void DrawTLStatComparison(int currentTL, int nextTL, ConfigNode nextConfig, float panelWidth)
        {
            float currentThrust = _module.configMaxThrust;
            FloatCurve currentIsp = ReadIspCurve(_module.config);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(panelWidth * 0.42f));
            GUILayout.Label($"<b>TL {currentTL}</b>  —  Active", EngineConfigStyles.TLStatHeader);
            DrawTLStats(currentThrust, currentIsp);
            GUILayout.EndVertical();

            if (nextConfig != null)
            {
                float nextThrust = 0f;
                if (nextConfig.TryGetValue(_module.thrustRating, ref nextThrust))
                    nextThrust = ThrustTL(nextThrust * _module.scale, nextConfig, nextTL);
                var techLevel = new TechLevel();
                techLevel.Load(nextConfig, _module.techNodes, _module.engineType, nextTL);
                FloatCurve nextIsp = GetTechLevelIspCurve(nextConfig, techLevel) ?? ReadIspCurve(nextConfig);
                if (nextIsp != null)
                    nextIsp = Utilities.Mod(nextIsp, ModuleEngineConfigsBase.ispSLMult, ModuleEngineConfigsBase.ispVMult);

                GUILayout.Label("→", EngineConfigStyles.TLStatHeader, GUILayout.Width(22f));
                GUILayout.BeginVertical();
                GUILayout.Label($"<b>TL {nextTL}</b>  —  Next Upgrade", EngineConfigStyles.TLStatHeader);
                DrawTLStats(nextThrust, nextIsp, currentThrust, currentIsp);
                GUILayout.EndVertical();
            }

            GUILayout.EndHorizontal();
        }

        private static void DrawTLStats(float thrust, FloatCurve isp, float currentThrust = 0f, FloatCurve currentIsp = null)
        {
            if (thrust > 0f)
                GUILayout.Label($"<color=#AAAAAA>Thrust:</color>  {Utilities.FormatThrust(thrust)}{FormatStatDelta(thrust, currentThrust)}", EngineConfigStyles.TLStatValue);

            float vacIsp = isp?.Evaluate(0f) ?? 0f;
            float slIsp = isp?.Evaluate(1f) ?? 0f;
            if (vacIsp > 0f)
                GUILayout.Label($"<color=#AAAAAA>Vac Isp:</color>  {vacIsp:F0} s{FormatStatDelta(vacIsp, currentIsp?.Evaluate(0f) ?? 0f)}", EngineConfigStyles.TLStatValue);
            if (slIsp > 0f)
                GUILayout.Label($"<color=#AAAAAA>ASL Isp:</color>  {slIsp:F0} s{FormatStatDelta(slIsp, currentIsp?.Evaluate(1f) ?? 0f)}", EngineConfigStyles.TLStatValue);
        }

        private static string FormatStatDelta(float value, float current)
        {
            if (current <= 0f || value == current)
                return string.Empty;
            float change = (value / current - 1f) * 100f;
            string color = change > 0f ? "#66FF99" : "#FF8080";
            return $"<color={color}> ({change:+0.0;-0.0;0.0}%)</color>";
        }

        /// <summary>
        /// Styled +/− navigation row for the expanded Tech Level panel.
        /// Draws a thin separator, then a centred row with coloured − / TL label / + controls
        /// that match the badge-track visual language.
        /// </summary>
        private void DrawStyledTechLevelButtons(string tlName, int nextTL, bool canUpgrade)
        {
            // ── Thin separator ────────────────────────────────────────────────────
            Rect sepRect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none,
                GUILayout.Height(1f), GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = new Color(0.35f, 0.38f, 0.48f, 0.8f);
                GUI.DrawTexture(sepRect, Texture2D.whiteTexture);
                GUI.color = Color.white;
            }

            GUILayout.Space(6f);

            // ── Determine button states ───────────────────────────────────────────
            bool canMinus = TechLevel.CanTL(_module.config, _module.techNodes, _module.engineType, _module.techLevel - 1)
                         && _module.techLevel > _module.minTechLevel;

            bool canPlus = false, canBuy = false;
            string plusLabel = "✕";
            Color plusBg = new Color(0.12f, 0.12f, 0.15f); // disabled
            double tlIncrMult = (double)(nextTL - _module.origTechLevel);

            if (canUpgrade)
            {
                if (UnlockedTL(tlName, nextTL))
                {
                    plusLabel = "+";
                    canPlus = true;
                    plusBg = new Color(0.04f, 0.20f, 0.15f); // teal – free upgrade
                }
                else
                {
                    double cost = EntryCostManager.Instance.TLEntryCost(tlName) * tlIncrMult;
                    double sciCost = EntryCostManager.Instance.TLSciEntryCost(tlName) * tlIncrMult;
                    bool autobuy = true;
                    plusLabel = string.Empty;
                    if (cost > 0d) { plusLabel += cost.ToString("N0") + "√"; autobuy = false; canBuy = true; }
                    if (sciCost > 0d) { if (cost > 0d) plusLabel += "/"; plusLabel += sciCost.ToString("N1") + "s"; autobuy = false; canBuy = true; }
                    if (autobuy)
                    {
                        EntryCostManager.Instance.SetTLUnlocked(tlName, nextTL);
                        plusLabel = "+"; canPlus = true; canBuy = false;
                        plusBg = new Color(0.04f, 0.20f, 0.15f); // teal
                    }
                    else
                    {
                        plusBg = new Color(0.22f, 0.10f, 0.02f); // amber – purchasable
                    }
                }
            }

            // ── Centred button row ────────────────────────────────────────────────
            Color origBg = GUI.backgroundColor;

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            // "−" button
            GUI.backgroundColor = canMinus
                ? new Color(0.18f, 0.22f, 0.35f)   // dim navy – available
                : new Color(0.12f, 0.12f, 0.15f);   // near-black – disabled
            if (GUILayout.Button("−", EngineConfigStyles.CompactButton,
                    GUILayout.Width(30f), GUILayout.Height(28f)) && canMinus)
                ApplyTechLevel(_module.techLevel - 1);
            GUI.backgroundColor = origBg;

            // Gold "Tech Level N" label
            GUILayout.Space(8f);
            GUILayout.Label(
                $"<color=#FFD700><b>Tech Level  {_module.techLevel}</b></color>",
                EngineConfigStyles.TLStatHeader,
                GUILayout.MinWidth(110f));
            GUILayout.Space(8f);

            // "+" / cost button
            GUI.backgroundColor = plusBg;
            if (GUILayout.Button(plusLabel, EngineConfigStyles.CompactButton,
                    GUILayout.MinWidth(30f), GUILayout.Height(28f)) && (canPlus || canBuy))
            {
                if (!canBuy || EntryCostManager.Instance.PurchaseTL(tlName, nextTL, tlIncrMult))
                    ApplyTechLevel(nextTL);
            }
            GUI.backgroundColor = origBg;

            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        /// <summary>
        /// Shared +/− button row used by both the compact selector and the expanded panel.
        /// Caller is responsible for wrapping in a BeginHorizontal/EndHorizontal if needed.
        /// </summary>
        private void DrawTechLevelButtons(string tlName)
        {
            string minusStr = "X";
            bool canMinus = false;
            if (TechLevel.CanTL(_module.config, _module.techNodes, _module.engineType, _module.techLevel - 1)
                && _module.techLevel > _module.minTechLevel)
            {
                minusStr = "-";
                canMinus = true;
            }
            if (GUILayout.Button(minusStr) && canMinus)
            {
                _module.techLevel--;
                _module.SetConfiguration();
                _module.UpdateSymmetryCounterparts();
                _module.MarkWindowDirty();
            }

            GUILayout.Label(_module.techLevel.ToString());

            string plusStr = "X";
            bool canPlus = false, canBuy = false;
            double tlIncrMult = (double)(_module.techLevel + 1 - _module.origTechLevel);
            if (TechLevel.CanTL(_module.config, _module.techNodes, _module.engineType, _module.techLevel + 1)
                && _module.techLevel < _module.maxTechLevel)
            {
                if (UnlockedTL(tlName, _module.techLevel + 1))
                {
                    plusStr = "+";
                    canPlus = true;
                }
                else
                {
                    double cost = EntryCostManager.Instance.TLEntryCost(tlName) * tlIncrMult;
                    double sciCost = EntryCostManager.Instance.TLSciEntryCost(tlName) * tlIncrMult;
                    bool autobuy = true;
                    plusStr = string.Empty;
                    if (cost > 0d) { plusStr += cost.ToString("N0") + "√"; autobuy = false; canBuy = true; }
                    if (sciCost > 0d) { if (cost > 0d) plusStr += "/"; plusStr += sciCost.ToString("N1") + "s"; autobuy = false; canBuy = true; }
                    if (autobuy)
                    {
                        EntryCostManager.Instance.SetTLUnlocked(tlName, _module.techLevel + 1);
                        plusStr = "+"; canPlus = true; canBuy = false;
                    }
                }
            }
            if (GUILayout.Button(plusStr) && (canPlus || canBuy))
            {
                if (!canBuy || EntryCostManager.Instance.PurchaseTL(tlName, _module.techLevel + 1, tlIncrMult))
                {
                    _module.techLevel++;
                    _module.SetConfiguration();
                    _module.UpdateSymmetryCounterparts();
                    _module.MarkWindowDirty();
                }
            }
        }

        #endregion
    }
}
