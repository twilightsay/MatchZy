using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Utils;
using System.Text.RegularExpressions;
using PanoramaVote;

namespace MatchZy
{
    public partial class MatchZy
    {
        [ConsoleCommand("css_whitelist", "Toggles Whitelisting of players")]
        [ConsoleCommand("css_wl", "Toggles Whitelisting of players")]
        public void OnWLCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (IsPlayerAdmin(player, "css_whitelist", "@css/config"))
            {
                isWhitelistRequired = !isWhitelistRequired;
                string WLStatus = isWhitelistRequired ? Localizer["matchzy.cc.enabled"] : Localizer["matchzy.cc.disabled"];
                if (player == null)
                {
                    ReplyToUserCommand(player, Localizer["matchzy.cc.wl", WLStatus]);
                }
                else
                {
                    PrintToPlayerChat(player, Localizer["matchzy.cc.wl", WLStatus]);
                }
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("css_save_nades_as_global", "Toggles Global Lineups for players")]
        [ConsoleCommand("css_globalnades", "Toggles Global Lineups for players")]
        public void OnSaveNadesAsGlobalCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (IsPlayerAdmin(player, "css_save_nades_as_global", "@css/config"))
            {
                isSaveNadesAsGlobalEnabled = !isSaveNadesAsGlobalEnabled;
                string GlobalNadesStatus = isSaveNadesAsGlobalEnabled ? Localizer["matchzy.cc.enabled"] : Localizer["matchzy.cc.disabled"];
                if (player == null)
                {
                    ReplyToUserCommand(player, Localizer["matchzy.cc.globalnades", GlobalNadesStatus]);
                }
                else
                {
                    PrintToPlayerChat(player, Localizer["matchzy.cc.globalnades", GlobalNadesStatus]);
                }
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("css_ready", "Marks the player ready")]
        public void OnPlayerReady(CCSPlayerController? player, CommandInfo? command)
        {
            if (player == null) return;
            Log($"[!ready command] Sent by: {player.UserId} readyAvailable: {readyAvailable} matchStarted: {matchStarted}");
            if (IsJoinReadyMode() && readyAvailable && !matchStarted)
            {
                PrintToPlayerChat(player, Localizer["matchzy.ready.joinmode"]);
                return;
            }
            if (readyAvailable && !matchStarted)
            {
                if (player.UserId.HasValue)
                {
                    if (!playerReadyStatus.ContainsKey(player.UserId.Value))
                    {
                        playerReadyStatus[player.UserId.Value] = false;
                    }
                    if (playerReadyStatus[player.UserId.Value])
                    {
                        PrintToPlayerChat(player, Localizer["matchzy.ready.markedready"]);
                    }
                    else
                    {
                        playerReadyStatus[player.UserId.Value] = true;
                        PrintToPlayerChat(player, Localizer["matchzy.ready.markedready"]);
                    }
                    CheckLiveRequired();
                    HandleClanTags();
                }
            }
        }

        [ConsoleCommand("css_unready", "Marks the player unready")]
        [ConsoleCommand("css_notready", "Marks the player unready")]
        public void OnPlayerUnReady(CCSPlayerController? player, CommandInfo? command)
        {
            if (player == null) return;
            Log($"[!unready command] {player.UserId}");
            if (IsJoinReadyMode() && readyAvailable && !matchStarted)
            {
                PrintToPlayerChat(player, Localizer["matchzy.ready.joinmode"]);
                return;
            }
            if (readyAvailable && !matchStarted)
            {
                if (player.UserId.HasValue)
                {
                    if (!playerReadyStatus.ContainsKey(player.UserId.Value))
                    {
                        playerReadyStatus[player.UserId.Value] = false;
                    }
                    if (!playerReadyStatus[player.UserId.Value])
                    {
                        PrintToPlayerChat(player, Localizer["matchzy.ready.markedunready"]);
                    }
                    else
                    {
                        playerReadyStatus[player.UserId.Value] = false;
                        PrintToPlayerChat(player, Localizer["matchzy.ready.markedunready"]);
                    }
                    HandleClanTags();
                }
            }
        }

        // ==================== 刀局选边相关 ====================

        [ConsoleCommand("css_stay", "Stays after knife round")]
        public void OnTeamStay(CCSPlayerController? player, CommandInfo? command)
        {
            if (player == null || !isSideSelectionPhase) return;
            if (isVoteInProgress && voteInProgressType == "knife_switch") return;

            Log($"[!stay command] {player.UserId}, TeamNum: {player.TeamNum}, knifeWinner: {knifeWinner}, isSideSelectionPhase: {isSideSelectionPhase}");

            if (player.TeamNum == knifeWinner)
            {
                PrintToAllChat(Localizer["matchzy.knife.decidedtostay", knifeWinnerName]);
                StartLive();
            }
        }

        [ConsoleCommand("css_switch", "Switch after knife round")]
        [ConsoleCommand("css_swap", "Switch after knife round")]
        public void OnTeamSwitch(CCSPlayerController? player, CommandInfo? command)
        {
            if (player == null || !isSideSelectionPhase) return;
            if (isVoteInProgress && voteInProgressType == "knife_switch") return;

            Log($"[!switch command] {player.UserId}, TeamNum: {player.TeamNum}, knifeWinner: {knifeWinner}, isSideSelectionPhase: {isSideSelectionPhase}");

            if (player.TeamNum == knifeWinner)
            {
                Server.ExecuteCommand("mp_swapteams;");
                SwapSidesInTeamData(true);
                PrintToAllChat(Localizer["matchzy.knife.decidedtoswitch", knifeWinnerName]);
                StartLive();
            }
        }

        [ConsoleCommand("css_knifevote", "Vote after knife round")]
        public void OnKnifeVote(CCSPlayerController? player, CommandInfo? command)
        {
            bool isConsole = (player == null);
            int playerId = isConsole ? -1 : player?.UserId ?? -1;
            int playerTeamNum = isConsole ? knifeWinner : player?.TeamNum ?? -1;

            Log($"[!knifevote command] 发起者: {(isConsole ? "控制台" : playerId.ToString())}, knifeWinner: {knifeWinner}, isSideSelectionPhase: {isSideSelectionPhase}");

            if (!isSideSelectionPhase) return;

            if (!isConsole && playerTeamNum != knifeWinner)
            {
                ReplyToUserCommand(player, "只有刀局获胜方才能发起换边投票。");
                return;
            }

            if (isVoteInProgress)
            {
                ReplyToUserCommand(player, "当前已有投票进行中，请稍后再试。");
                return;
            }

            RecipientFilter teamFilter = new RecipientFilter();
            foreach (var p in Utilities.GetPlayers())
            {
                if (p != null && p.TeamNum == knifeWinner && p.IsValid && p.Connected == PlayerConnectedState.Connected)
                {
                    teamFilter.Add(p);
                }
            }

            if (teamFilter.Count == 0)
            {
                if (!isConsole)
                    ReplyToUserCommand(player, "你的队伍没有有效玩家，无法发起投票。");
                return;
            }

            isVoteInProgress = true;
            voteInProgressType = "knife_switch";
            CPanoramaVote.votePassedMessage = "#SFUI_vote_passed";
            CPanoramaVote.vote_type_int = -1;
            voteHandler.Init();

            Server.NextFrame(() =>
            {
                voteHandler.SendYesNoVote(
                    30.0f,
                    VoteConstants.VOTE_CALLER_SERVER,
                    "#SFUI_Vote_SwapCamp_PWA",
                    $"{knifeWinnerName} 是否选择交换阵营？",
                    teamFilter,
                    (info) => HandleKnifeVoteResult(info, teamFilter.Count),
                    VoteHandlerCallback
                );
            });
        }

        private bool HandleKnifeVoteResult(YesNoVoteInfo info, int totalEligibleVoters)
        {
            isVoteInProgress = false;
            CPanoramaVote.CurrentVoteType = voteInProgressType;

            Server.PrintToChatAll($"[{ChatColors.Green}比赛系统{ChatColors.White}] {ChatColors.Green}刀局投票结果: {ChatColors.Red}不换边 = {ChatColors.Green}{info.no_votes} | {ChatColors.Red}换边 = {ChatColors.Green}{info.yes_votes}");

            int requiredVotes = (int)Math.Ceiling(totalEligibleVoters * 0.6);
            bool votePassed = info.yes_votes >= requiredVotes;

            if (votePassed)
            {
                Server.PrintToChatAll($"[{ChatColors.Green}比赛系统{ChatColors.White}] 投票结果: {knifeWinnerName} 决定{ChatColors.Red}换边{ChatColors.White}。");
                Server.ExecuteCommand("mp_swapteams;");
                SwapSidesInTeamData(true);
                CPanoramaVote.votePassedMessage = "#SFUI_Vote_SwapCamp_Passed_PWA";
                CPanoramaVote.votePassedChatMessage = $"{knifeWinnerName} 决定换边";
            }
            else
            {
                Server.PrintToChatAll($"[{ChatColors.Green}比赛系统{ChatColors.White}] 投票结果: {knifeWinnerName} 决定{ChatColors.Green}不换边{ChatColors.White}。");
            }

            Server.ExecuteCommand("mp_warmup_pausetimer 0;");
            Server.ExecuteCommand("mp_warmuptime 15;");
            isSideSelectionPhase = false;

            Server.NextFrame(() =>
            {
                Server.PrintToChatAll($"[{ChatColors.Green}比赛系统{ChatColors.White}] 比赛将在 15 秒后开始。");
            });

            _ = Task.Run(async () =>
            {
                await Task.Delay(18000);
                Server.NextFrame(() => StartLive());
            });

            return votePassed;
        }

        [ConsoleCommand("css_t", "Switches team to Terrorist")]
        public void OnTCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (isVoteInProgress && voteInProgressType == "knife_switch") return;
            if (player == null || player.UserId == null) return;

            if (isVeto)
            {
                HandleSideChoice(CsTeam.Terrorist, player.UserId.Value);
                return;
            }

            if (isSideSelectionPhase && player.TeamNum == knifeWinner)
            {
                if (player.Team == CsTeam.Terrorist)
                    OnTeamStay(player, command);
                else
                    OnTeamSwitch(player, command);
                return;
            }

            if (!isPractice) return;
            SideSwitchCommand(player, CsTeam.Terrorist);
        }

        [ConsoleCommand("css_ct", "Switches team to Counter-Terrorist")]
        public void OnCTCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (isVoteInProgress && voteInProgressType == "knife_switch") return;
            if (player == null || player.UserId == null) return;

            if (isVeto)
            {
                HandleSideChoice(CsTeam.CounterTerrorist, player.UserId.Value);
                return;
            }

            if (isSideSelectionPhase && player.TeamNum == knifeWinner)
            {
                if (player.Team == CsTeam.CounterTerrorist)
                    OnTeamStay(player, command);
                else
                    OnTeamSwitch(player, command);
                return;
            }

            if (!isPractice) return;
            SideSwitchCommand(player, CsTeam.CounterTerrorist);
        }

        // ==================== 暂停相关命令 ====================

        [ConsoleCommand("css_tech", "Pause the match")]
        public void OnTechCommand(CCSPlayerController? player, CommandInfo? command)
        {
            PauseMatch(player, command);
        }

        [ConsoleCommand("css_pause", "Pause the match")]
        public void OnPauseCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (isPauseCommandForTactical)
            {
                OnTacCommand(player, command);
            }
            else
            {
                PauseMatch(player, command);
            }
        }

        [ConsoleCommand("css_fp", "Pause the match an admin")]
        [ConsoleCommand("css_forcepause", "Pause the match as an admin")]
        [ConsoleCommand("sm_pause", "Pause the match as an admin")]
        public void OnForcePauseCommand(CCSPlayerController? player, CommandInfo? command)
        {
            ForcePauseMatch(player, command);
        }

        [ConsoleCommand("css_fup", "Unpause the match an admin")]
        [ConsoleCommand("css_forceunpause", "Unpause the match as an admin")]
        [ConsoleCommand("sm_unpause", "Unpause the match as an admin")]
        public void OnForceUnpauseCommand(CCSPlayerController? player, CommandInfo? command)
        {
            ForceUnpauseMatch(player, command);
        }

        [ConsoleCommand("css_unpause", "Vote to unpause the match")]
        [ConsoleCommand("css_un", "Vote to unpause the match")]
        [ConsoleCommand("css_up", "Vote to unpause the match")]
        public void OnUnpauseCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (player == null) return;
            if (!isMatchLive || !isPaused) return;

            // 管理员强制暂停只能由管理员解除
            if ((string)unpauseData["pauseTeam"] == "Admin" || pauseTeamName1 == "管理员强制")
            {
                PrintToPlayerChat(player, Localizer["matchzy.pause.onlyadmincanunpause"]);
                return;
            }

            if (isVoteInProgress)
            {
                ReplyToUserCommand(player, "当前已有投票进行中，请稍后再试。");
                return;
            }

            // 冷却 30 秒
            if ((DateTime.Now - lastUnpauseVoteTime).TotalSeconds < 30)
            {
                ReplyToUserCommand(player, "请稍后再发起解除暂停投票。");
                return;
            }
            lastUnpauseVoteTime = DateTime.Now;

            RecipientFilter allFilter = new();
            foreach (var p in Utilities.GetPlayers())
            {
                if (p != null && p.IsValid && !p.IsBot && !p.IsHLTV
                    && (p.TeamNum == 2 || p.TeamNum == 3)
                    && p.Connected == PlayerConnectedState.Connected)
                {
                    allFilter.Add(p);
                }
            }

            if (allFilter.Count == 0) return;

            isVoteInProgress = true;
            voteInProgressType = "unpause";
            CPanoramaVote.votePassedMessage = "#SFUI_vote_passed";
            CPanoramaVote.votePassedChatMessage = "Vote Passed!";
            CPanoramaVote.vote_type_int = 10;
            voteHandler.Init();

            Server.NextFrame(() =>
            {
                voteHandler.SendYesNoVote(
                    20.0f,
                    player.Slot,
                    "#SFUI_Vote_Unpause_PWA",
                    "是否同意解除暂停？",
                    allFilter,
                    HandleUnpauseVoteResult,
                    VoteHandlerCallback
                );
            });
        }

        private bool HandleUnpauseVoteResult(YesNoVoteInfo info)
        {
            isVoteInProgress = false;
            CPanoramaVote.CurrentVoteType = voteInProgressType;

            int totalPlayers = Utilities.GetPlayers()
                .Count(p => p != null && p.IsValid && !p.IsBot && !p.IsHLTV
                         && (p.TeamNum == 2 || p.TeamNum == 3)
                         && p.Connected == PlayerConnectedState.Connected);

            Server.PrintToChatAll($"[{ChatColors.Green}比赛系统{ChatColors.White}] {ChatColors.Green}解除暂停投票结果: {ChatColors.Red}否 = {ChatColors.Green}{info.no_votes} | {ChatColors.Red}是 = {ChatColors.Green}{info.yes_votes} / {totalPlayers}");

            if (info.yes_votes == totalPlayers && totalPlayers > 0)
            {
                Server.PrintToChatAll($"[{ChatColors.Green}比赛系统{ChatColors.White}] 投票结果: {ChatColors.Green}解除暂停");
                CPanoramaVote.votePassedMessage = "#SFUI_Vote_Unpause_Passed_PWA";
                CPanoramaVote.votePassedChatMessage = "Vote Passed!";

                StopAutoUnpauseTimer();
                UnpauseMatch();
                return true;
            }

            foreach (var p in Utilities.GetPlayers())
            {
                if (p == null || !p.IsValid || p.IsBot || p.IsHLTV || p.Connected != PlayerConnectedState.Connected)
                    continue;

                if (!votedPlayers.Contains(p.Slot))
                {
                    Server.PrintToChatAll($"[{ChatColors.Green}比赛系统{ChatColors.White}] {ChatColors.White}{p.PlayerName} {ChatColors.Red}投票超时");
                }
            }

            Server.PrintToChatAll($"[{ChatColors.Green}比赛系统{ChatColors.White}] 投票结果: {ChatColors.Red}未解除暂停（需要所有人同意）");
            return false;
        }

        // ==================== 其余原有命令 ====================

        [ConsoleCommand("css_tac", "Starts a tactical timeout for the requested team")]
        public void OnTacCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (player == null) return;

            if (matchStarted && isMatchLive)
            {
                Log($"[.tac command sent via chat] Sent by: {player.UserId}, connectedPlayers: {connectedPlayers}");
                if (isPaused)
                {
                    ReplyToUserCommand(player, Localizer["matchzy.cc.matchpaused"]);
                    return;
                }
                var gameRules = Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules").First().GameRules!;
                if (player.TeamNum == 2)
                {
                    if (gameRules.TerroristTimeOuts > 0)
                        Server.ExecuteCommand("timeout_terrorist_start");
                    else
                        ReplyToUserCommand(player, Localizer["matchzy.cc.nomorepauses"]);
                }
                else if (player.TeamNum == 3)
                {
                    if (gameRules.CTTimeOuts > 0)
                        Server.ExecuteCommand("timeout_ct_start");
                    else
                        ReplyToUserCommand(player, Localizer["matchzy.cc.nomorepauses"]);
                }
            }
        }

        [ConsoleCommand("css_skipveto", "Skips the current veto phase")]
        [ConsoleCommand("css_sv", "Skips the current veto phase")]
        public void OnSkipVetoCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (IsPlayerAdmin(player, "css_skipveto", "@css/config"))
            {
                if (matchStarted)
                {
                    if (player == null)
                        ReplyToUserCommand(player, Localizer["matchzy.cc.skipvetomatchstarted"]);
                    else
                        PrintToPlayerChat(player, Localizer["matchzy.cc.skipvetomatchstarted"]);
                }
                else
                {
                    SkipVeto();
                    if (player == null)
                        ReplyToUserCommand(player, Localizer["matchzy.cc.skipveto"]);
                    else
                        PrintToPlayerChat(player, Localizer["matchzy.cc.skipveto"]);
                }
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("css_roundknife", "Toggles knife round for the match")]
        [ConsoleCommand("css_rk", "Sets knife round state for the match (0 = disabled, 1 = enabled)")]
		public void OnKnifeCommand(CCSPlayerController? player, CommandInfo? command)
{
    if (!IsPlayerAdmin(player, "css_roundknife", "@css/config"))
    {
        SendPlayerNotAdminMessage(player);
        return;
    }

    string args = command?.ArgString.Trim() ?? "";
    
    if (args == "1")
    {
        isKnifeRequired = true;
    }
    else if (args == "0")
    {
        isKnifeRequired = false;
    }
    else
    {
        ReplyToUserCommand(player, $"{Localizer["matchzy.cc.invalid_argument"]} (use 0 or 1)");
        return;
    }

    string knifeStatus = isKnifeRequired ? Localizer["matchzy.cc.enabled"] : Localizer["matchzy.cc.disabled"];
    
    if (player == null)
    {
        ReplyToUserCommand(player, Localizer["matchzy.cc.roundknife", knifeStatus]);
    }
    else
    {
        PrintToPlayerChat(player, Localizer["matchzy.cc.roundknife", knifeStatus]);
    }
}

        [ConsoleCommand("css_readyrequired", "Sets number of ready players required to start the match")]
        public void OnReadyRequiredCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (IsPlayerAdmin(player, "css_readyrequired", "@css/config"))
            {
                if (command.ArgCount >= 2)
                {
                    string commandArg = command.ArgByIndex(1);
                    HandleReadyRequiredCommand(player, commandArg);
                }
                else
                {
                    string minimumReadyRequiredFormatted = (player == null) ? $"{minimumReadyRequired}" : $"{ChatColors.Green}{minimumReadyRequired}{ChatColors.Default}";
                    ReplyToUserCommand(player, Localizer["matchzy.cc.minreadyrequired", minimumReadyRequiredFormatted]);
                }
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("css_settings", "Shows the current match configuration/settings")]
        public void OnMatchSettingsCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (player == null) return;

            if (IsPlayerAdmin(player, "css_settings", "@css/config"))
            {
                string knifeStatus = isKnifeRequired ? Localizer["matchzy.cc.enabled"] : Localizer["matchzy.cc.disabled"];
                string playoutStatus = isPlayOutEnabled ? Localizer["matchzy.cc.enabled"] : Localizer["matchzy.cc.disabled"];
                PrintToPlayerChat(player, Localizer["matchzy.cc.currentsettings"]);
                PrintToPlayerChat(player, Localizer["matchzy.cc.knifestatus", knifeStatus]);
                if (isMatchSetup)
                {
                    PrintToPlayerChat(player, Localizer["matchzy.cc.minreadyplayersperteam", matchConfig.MinPlayersToReady]);
                    PrintToPlayerChat(player, Localizer["matchzy.cc.minreadyspecs", matchConfig.MinSpectatorsToReady]);
                }
                else
                {
                    PrintToPlayerChat(player, Localizer["matchzy.cc.minreadyplayers", minimumReadyRequired]);
                }
                PrintToPlayerChat(player, Localizer["matchzy.cc.playoutstatus", playoutStatus]);
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("css_endmatch", "Ends and resets the current match")]
        [ConsoleCommand("get5_endmatch", "Ends and resets the current match")]
        [ConsoleCommand("css_forceend", "Ends and resets the current match")]
        public void OnEndMatchCommand(CCSPlayerController? player, CommandInfo? command)
        {
            string winnerArg = command?.ArgCount > 1 ? command.ArgByIndex(1) : "";
            HandleEndMatchCommand(player, winnerArg);
        }

        public void HandleEndMatchCommand(CCSPlayerController? player, string winnerArg)
        {
            if (IsPlayerAdmin(player, "css_endmatch", "@css/config"))
            {
                if (!isPractice)
                {
                    winnerArg = winnerArg.Trim().ToLowerInvariant();
                    Team? forcedWinner = winnerArg switch
                    {
                        "team1" => matchzyTeam1,
                        "team2" => matchzyTeam2,
                        _ => null,
                    };
                    if (winnerArg != "" && forcedWinner == null)
                    {
                        ReplyToUserCommand(player, Localizer["matchzy.cc.usage", ".forceend [team1|team2]"]);
                        return;
                    }
                    if (forcedWinner != null && !isMatchSetup && !matchStarted)
                    {
                        ReplyToUserCommand(player, Localizer["matchzy.cc.endmatchnomatch"]);
                        return;
                    }
                    PrintToAllChat(Localizer["matchzy.cc.endmatch"]);
                    if ((isMatchSetup || matchStarted) && !seriesEnded)
                    {
                        ForceEndSeries(forcedWinner);
                    }
                    else
                    {
                        ResetMatch();
                    }
                }
                else
                {
                    ReplyToUserCommand(player, Localizer["matchzy.cc.endmatchispracc"]);
                }
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("css_restart", "Restarts the match")]
        [ConsoleCommand("css_rr", "Restarts the match")]
        public void OnRestartMatchCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (IsPlayerAdmin(player, "css_restart", "@css/config"))
            {
                if (!isPractice)
                {
                    if (matchStarted && liveMatchId != -1 && !seriesEnded)
                    {
                        long matchId = liveMatchId;
                        (int team1SeriesScore, int team2SeriesScore) = (matchzyTeam1.seriesScore, matchzyTeam2.seriesScore);
                        database.SetMatchEndData(matchId, "", team1SeriesScore, team2SeriesScore);
                    }
                    ResetMatch();
                }
                else
                {
                    ReplyToUserCommand(player, Localizer["matchzy.cc.rrispracc"]);
                }
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("css_map", "Changes the map using changelevel")]
        public void OnChangeMapCommand(CCSPlayerController? player, CommandInfo command)
        {
            var mapName = command.ArgByIndex(1);
            HandleMapChangeCommand(player, mapName);
        }

        [ConsoleCommand("css_rmap", "Reloads the current map")]
        private void OnMapReloadCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (!IsPlayerAdmin(player, "css_rmap", "@css/map"))
            {
                SendPlayerNotAdminMessage(player);
                return;
            }
            string currentMapName = Server.MapName;
            if (long.TryParse(currentMapName, out _))
            {
                KickBots();
                Server.ExecuteCommand($"host_workshop_map \"{currentMapName}\"");
            }
            else if (Server.IsMapValid(currentMapName))
            {
                KickBots();
                Server.ExecuteCommand($"changelevel \"{currentMapName}\"");
            }
            else
            {
                ReplyToUserCommand(player, Localizer["matchzy.cc.invalidmap"]);
            }
        }

        [ConsoleCommand("css_start", "Force starts the match")]
        [ConsoleCommand("css_force", "Force starts the match")]
        [ConsoleCommand("css_forcestart", "Force starts the match")]
        public void OnStartCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (IsPlayerAdmin(player, "css_start", "@css/config"))
            {
                if (isPractice)
                {
                    ReplyToUserCommand(player, Localizer["matchzy.cc.startisprac"]);
                    return;
                }
                if (matchStarted)
                {
                    ReplyToUserCommand(player, Localizer["matchzy.cc.startmatchstarted"]);
                }
                else
                {
                    PrintToAllChat(Localizer["matchzy.cc.gamestarted"]);
                    HandleMatchStart();
                }
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("css_asay", "Say as an admin")]
        public void OnAdminSay(CCSPlayerController? player, CommandInfo? command)
        {
            if (command == null) return;
            if (player == null)
            {
                Server.PrintToChatAll($"{adminChatPrefix} {command.ArgString}");
                return;
            }
            if (!IsPlayerAdmin(player, "css_asay", "@css/chat"))
            {
                SendPlayerNotAdminMessage(player);
                return;
            }
            string message = "";
            for (int i = 1; i < command.ArgCount; i++)
            {
                message += command.ArgByIndex(i) + " ";
            }
            Server.PrintToChatAll($"{adminChatPrefix} {message}");
        }

        [ConsoleCommand("reload_admins", "Reload admins of MatchZy")]
        public void OnReloadAdmins(CCSPlayerController? player, CommandInfo? command)
        {
            if (IsPlayerAdmin(player, "reload_admins", "@css/config"))
            {
                LoadAdmins();
                UpdatePlayersMap();
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("css_match", "Starts match mode")]
        public void OnMatchCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (!IsPlayerAdmin(player, "css_match", "@css/map", "@custom/prac"))
            {
                SendPlayerNotAdminMessage(player);
                return;
            }

            if (matchStarted)
            {
                ReplyToUserCommand(player, Localizer["matchzy.cc.match"]);
                return;
            }

            StartMatchMode();
        }

        [ConsoleCommand("css_exitprac", "Starts match mode")]
        public void OnExitPracCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (!IsPlayerAdmin(player, "css_exitprac", "@css/map", "@custom/prac"))
            {
                SendPlayerNotAdminMessage(player);
                return;
            }

            if (matchStarted)
            {
                ReplyToUserCommand(player, Localizer["matchzy.cc.exitprac"]);
                return;
            }

            StartMatchMode();
        }

        [ConsoleCommand("css_rcon", "Triggers provided command on the server")]
        public void OnRconCommand(CCSPlayerController? player, CommandInfo command)
        {
            if (!IsPlayerAdmin(player, "css_rcon", "@css/rcon"))
            {
                SendPlayerNotAdminMessage(player);
                return;
            }
            Log($"[RCON] {player?.PlayerName ?? "Console"} ({player?.SteamID.ToString() ?? "-"}) executed: {MatchZySecurity.RedactConsoleCommand(command.ArgString)}");
            Server.ExecuteCommand(command.ArgString);
            ReplyToUserCommand(player, Localizer["matchzy.cc.rcon"]);
        }

        [ConsoleCommand("css_help", "Triggers provided command on the server")]
        public void OnHelpCommand(CCSPlayerController? player, CommandInfo? command)
        {
            SendAvailableCommandsMessage(player);
        }

        [ConsoleCommand("css_playout", "Toggles playout (Playing of max rounds)")]
        public void OnPlayoutCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (IsPlayerAdmin(player, "css_playout", "@css/config"))
            {
                isPlayOutEnabled = !isPlayOutEnabled;
                string playoutStatus = isPlayOutEnabled ? Localizer["matchzy.cc.enabled"] : Localizer["matchzy.cc.disabled"];
                if (player == null)
                    ReplyToUserCommand(player, Localizer["matchzy.cc.playout", playoutStatus]);
                else
                    PrintToPlayerChat(player, Localizer["matchzy.cc.playout", playoutStatus]);

                HandlePlayoutConfig();
            }
            else
            {
                SendPlayerNotAdminMessage(player);
            }
        }

        [ConsoleCommand("version", "Returns server version")]
        public void OnVersionCommand(CCSPlayerController? player, CommandInfo? command)
        {
            if (command == null) return;
            string steamInfFilePath = Path.Combine(Server.GameDirectory, "csgo", "steam.inf");

            if (!File.Exists(steamInfFilePath))
            {
                command.ReplyToCommand("Unable to locate steam.inf file!");
            }
            var steamInfContent = File.ReadAllText(steamInfFilePath);

            Regex regex = new(@"ServerVersion=(\d+)");
            Match match = regex.Match(steamInfContent);

            string? serverVersion = match.Success ? match.Groups[1].Value : null;
            command.ReplyToCommand((serverVersion != null) ? $"Protocol version {serverVersion} [{serverVersion}/{serverVersion}]" : "Unable to get server version");
        }

        public HookResult OnConsoleNoClip(CCSPlayerController? player, CommandInfo? cmd)
        {
            if (player == null || !player.PawnIsAlive || player.Team == CsTeam.Spectator || player.Team == CsTeam.None)
                return HookResult.Stop;
            bool cheatsEnabled = ConVar.Find("sv_cheats")!.GetPrimitiveValue<bool>();
            if (!cheatsEnabled)
            {
                return HookResult.Stop;
            }

            if (player.PlayerPawn.Value!.MoveType == MoveType_t.MOVETYPE_NOCLIP)
            {
                player.PlayerPawn.Value.MoveType = MoveType_t.MOVETYPE_WALK;
                player.PlayerPawn.Value.ActualMoveType = MoveType_t.MOVETYPE_WALK;
                Utilities.SetStateChanged(player.PlayerPawn.Value, "CBaseEntity", "m_MoveType");
            }
            else
            {
                player.PlayerPawn.Value.MoveType = MoveType_t.MOVETYPE_NOCLIP;
                player.PlayerPawn.Value.ActualMoveType = MoveType_t.MOVETYPE_OBSERVER;
                Utilities.SetStateChanged(player.PlayerPawn.Value, "CBaseEntity", "m_MoveType");
            }

            return HookResult.Stop;
        }
    }
}