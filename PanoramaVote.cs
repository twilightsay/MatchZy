using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.UserMessages;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Timers;

namespace PanoramaVote;

public enum CastVote
{
    VOTE_NOTINCLUDED = -1,
    VOTE_OPTION1,  // Use this for Yes
    VOTE_OPTION2,  // Use this for No
    VOTE_OPTION3,
    VOTE_OPTION4,
    VOTE_OPTION5,
    VOTE_UNCAST = 5
}

public enum YesNoVoteEndReason
{
    VoteEnd_AllVotes = 0,   // All possible votes were cast
    VoteEnd_TimeUp = 11,    // Time ran out
    VoteEnd_Cancelled = 5   // The vote got cancelled
}

public enum YesNoVoteAction
{
    VoteAction_Start,  // nothing passed
    VoteAction_Vote,   // param1 = client slot, param2 = choice (VOTE_OPTION1 = yes, VOTE_OPTION2 = no)
    VoteAction_End     // param1 = YesNoVoteEndReason reason why the vote ended
}

public class YesNoVoteInfo
{
    public int num_votes;                // Number of votes tallied in total
    public int yes_votes;                // Number of votes for yes
    public int no_votes;                 // Number of votes for no
    public int num_clients;              // Number of clients who could vote
    public Dictionary<int, (int, int)> clientInfo = new Dictionary<int, (int, int)>();
}

public class VoteConstants
{
    public const int VOTE_CALLER_SERVER = 99;
    public const int VOTE_NOTINCLUDED = -1;
    public const int VOTE_UNCAST = 5;
    public const int MAXPLAYERS = 64;
}

public delegate void YesNoVoteHandler(YesNoVoteAction action, int param1, int param2);
public delegate bool YesNoVoteResult(YesNoVoteInfo info);

public class CPanoramaVote
{
    private int m_iVoteCount = 0;
    private bool m_bIsVoteInProgress = false;
    private int m_iEarlyPassYesVotes = 0;   // 0 表示不启用，>0 表示达到这个赞成票数就提前结束
    private YesNoVoteHandler? m_VoteHandler = null;
    private YesNoVoteResult? m_VoteResult = null;
    private int m_iVoterCount = 0;
    private int[] m_iVoters = new int[VoteConstants.MAXPLAYERS];
    public int m_iCurrentVoteCaller;
    private string m_szCurrentVoteTitle = string.Empty;
    private string m_szCurrentVoteDetailStr = string.Empty;
    public static string votePassedMessage = "#SFUI_vote_passed";
    public static string votePassedChatMessage = "Vote Passed!";
    public static int vote_type_int = -1;
    public static string CurrentVoteType = string.Empty;
    private CVoteController? VoteController = null;
    private RecipientFilter CurrentVotefilter = new RecipientFilter();
    private BasePlugin plugin;

    public CPanoramaVote(BasePlugin basePlugin)
    {
        plugin = basePlugin;
        RegisterCommands(basePlugin);
        Reset();
    }

    /// <summary>
    /// Resets the vote state, clearing any ongoing vote information.
    /// </summary>
    private void Reset(CVoteController? voteController = null)
    {
        m_bIsVoteInProgress = false;
        m_VoteHandler = null;
        m_VoteResult = null;
        m_szCurrentVoteTitle = string.Empty;
        m_szCurrentVoteDetailStr = string.Empty;
        m_iEarlyPassYesVotes = 0;

        if (voteController != null)
        {
            for (int i = 0; i < VoteConstants.MAXPLAYERS; i++)
            {
                voteController.VotesCast[i] = (int)CastVote.VOTE_UNCAST;
            }

            voteController.VoteOptionCount[0] = 0;
            voteController.VoteOptionCount[1] = 0;
            voteController.VoteOptionCount[2] = 0;
            voteController.VoteOptionCount[3] = 0;
            voteController.VoteOptionCount[4] = 0;
        }
    }

    /// <summary>
    /// Initializes the vote controller if a vote is not already in progress.
    /// </summary>
    public void Init()
    {
        if (m_bIsVoteInProgress) return;

        var controllers = Utilities.FindAllEntitiesByDesignerName<CVoteController>("vote_controller");
        CVoteController? pVoteController = controllers.LastOrDefault();
        if (pVoteController == null) return;

        VoteController = pVoteController;
    }

    /// <summary>
    /// Handles the event when a vote is cast by a player.
    /// </summary>
    public void VoteCast(GameEvent pEvent)
{
    if (VoteController == null || !m_bIsVoteInProgress)
        return;

    try
    {
        var pVoter = new CCSPlayerController(NativeAPI.GetEventPlayerController(pEvent.Handle, "userid"));
        if (pVoter == null || !pVoter.IsValid)
            return;

        int slot = pVoter.Slot;
        if (slot < 0 || slot >= VoteConstants.MAXPLAYERS)
            return;

        int voteOption = NativeAPI.GetEventInt(pEvent.Handle, "vote_option");
        if (voteOption < 0 || voteOption >= 5)
            return;

        // 调试日志（先加上，方便看实际数据）
        Console.WriteLine($"[VoteCast] {pVoter.PlayerName} slot={slot} option={voteOption} | " +
                          $"VotesCast={VoteController.VotesCast[slot]} | " +
                          $"Yes={VoteController.VoteOptionCount[0]} No={VoteController.VoteOptionCount[1]}");

        // 如果引擎已经写过这张票，就不要再 ++ 了
        int currentVote = VoteController.VotesCast[slot];
        if (currentVote == voteOption)
        {
            // 引擎已经记过这张票，只做回调和刷新
            m_VoteHandler?.Invoke(YesNoVoteAction.VoteAction_Vote, slot, voteOption);
            UpdateVoteCounts();
            CheckForEarlyVoteClose();
            return;
        }

        // 引擎还没写，或者是改票
        if (currentVote != (int)CastVote.VOTE_UNCAST && currentVote >= 0 && currentVote < 5)
        {
            VoteController.VoteOptionCount[currentVote]--;
        }

        VoteController.VotesCast[slot] = voteOption;
        VoteController.VoteOptionCount[voteOption]++;

        m_VoteHandler?.Invoke(YesNoVoteAction.VoteAction_Vote, slot, voteOption);
        UpdateVoteCounts();
        CheckForEarlyVoteClose();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[VoteCast Error] {ex.Message}");
    }
}

    /// <summary>
    /// Removes a player from the current vote.
    /// </summary>
    public void RemovePlayerFromVote(int iSlot)
    {
        if (!m_bIsVoteInProgress) return;

        bool found = false;
        for (int i = 0; i < m_iVoterCount; i++)
        {
            if (m_iVoters[i] == iSlot)
                found = true;
            else if (found)
                m_iVoters[i - 1] = m_iVoters[i];
        }

        if (found)
        {
            m_iVoterCount--;
            m_iVoters[m_iVoterCount] = -1;
            CheckForEarlyVoteClose();
        }
    }

    /// <summary>
    /// Checks if a player is in the current vote pool.
    /// </summary>
    public bool IsPlayerInVotePool(int iSlot)
    {
        if (!m_bIsVoteInProgress || iSlot < 0 || iSlot >= VoteConstants.MAXPLAYERS)
            return false;

        for (int i = 0; i < m_iVoterCount; i++)
        {
            if (m_iVoters[i] == iSlot)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Redraws the vote UI for a specific client.
    /// </summary>
    public bool RedrawVoteToClient(int iSlot)
    {
        if (VoteController == null || !m_bIsVoteInProgress)
            return false;

        if (iSlot < 0 || iSlot >= VoteConstants.MAXPLAYERS)
            return false;

        int myVote = VoteController.VotesCast[iSlot];
        if (myVote != (int)CastVote.VOTE_UNCAST && myVote >= 0 && myVote < 5)
        {
            VoteController.VoteOptionCount[myVote]--;
            VoteController.VotesCast[iSlot] = (int)CastVote.VOTE_UNCAST;
            UpdateVoteCounts();
        }

        SendVoteStartUM(new RecipientFilter(iSlot));
        return true;
    }

    /// <summary>
    /// Updates the vote counts and fires a vote changed event.
    /// </summary>
    public void UpdateVoteCounts()
    {
        if (VoteController == null) return;

        try
        {
            var pEventPtr = NativeAPI.CreateEvent("vote_changed", true);

            NativeAPI.SetEventInt(pEventPtr, "vote_option1", VoteController.VoteOptionCount[0]);
            NativeAPI.SetEventInt(pEventPtr, "vote_option2", VoteController.VoteOptionCount[1]);
            NativeAPI.SetEventInt(pEventPtr, "vote_option3", VoteController.VoteOptionCount[2]);
            NativeAPI.SetEventInt(pEventPtr, "vote_option4", VoteController.VoteOptionCount[3]);
            NativeAPI.SetEventInt(pEventPtr, "vote_option5", VoteController.VoteOptionCount[4]);
            NativeAPI.SetEventInt(pEventPtr, "potentialVotes", m_iVoterCount);

            NativeAPI.FireEvent(pEventPtr, false);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[UpdateVoteCounts Error] {ex.Message}");
        }
    }

    /// <summary>
    /// Checks if a vote is currently in progress.
    /// </summary>
    public bool IsVoteInProgress()
    {
        return m_bIsVoteInProgress;
    }

    /// <summary>
    /// Starts a new Yes/No vote for Specific Players.
    /// </summary>
    public bool SendYesNoVote(float flDuration, int iCaller, string sVoteTitle, string sDetailStr, RecipientFilter pFilter, YesNoVoteResult resultCallback, YesNoVoteHandler? handler = null, int earlyPassYesVotes = 0)
    {
        if (VoteController == null)
            return false;

        if (m_bIsVoteInProgress)
        {
            Console.WriteLine($"[Vote Error] A vote is already in progress.");
            return false;
        }

        if (pFilter == null || pFilter.Count <= 0)
            return false;

        if (resultCallback == null)
            return false;

        Reset(VoteController);
        Console.WriteLine($"[Vote Start] Starting a new vote [id:{m_iVoteCount}]. Duration:{flDuration} Caller:{iCaller} NumClients:{pFilter.Count}");

        m_bIsVoteInProgress = true;
        CurrentVotefilter = pFilter;
        InitVoters(pFilter);

        VoteController.PotentialVotes = m_iVoterCount;
        VoteController.ActiveIssueIndex = 2;

        m_VoteResult = resultCallback;
        m_VoteHandler = handler;
        m_iEarlyPassYesVotes = earlyPassYesVotes;

        m_iCurrentVoteCaller = iCaller;
        m_szCurrentVoteTitle = sVoteTitle;
        m_szCurrentVoteDetailStr = sDetailStr;

        // 1. 先发送 VoteStart UserMessage 并触发开始回调，让客户端弹出投票面板
        UpdateVoteCounts();
        SendVoteStartUM(pFilter);
        m_VoteHandler?.Invoke(YesNoVoteAction.VoteAction_Start, 0, 0);

        // 2. 发起人自动同意：延迟到下一帧，确保客户端已收到 VoteStart 并初始化面板
        if (iCaller != VoteConstants.VOTE_CALLER_SERVER)
        {
            var callerPlayer = Utilities.GetPlayerFromSlot(iCaller);
            if (callerPlayer != null && callerPlayer.IsValid && !callerPlayer.IsBot)
            {
                Server.NextFrame(() =>
                {
                    try
                    {
                        if (!m_bIsVoteInProgress || VoteController == null || !callerPlayer.IsValid)
                            return;

                        int callerSlot = callerPlayer.Slot;
                        if (callerSlot < 0 || callerSlot >= VoteConstants.MAXPLAYERS)
                            return;

                        if (VoteController.VotesCast[callerSlot] == (int)CastVote.VOTE_UNCAST)
                        {
                            VoteController.VotesCast[callerSlot] = (int)CastVote.VOTE_OPTION1;
                            VoteController.VoteOptionCount[(int)CastVote.VOTE_OPTION1]++;
                        }

                        //m_VoteHandler?.Invoke(YesNoVoteAction.VoteAction_Vote, callerSlot, (int)CastVote.VOTE_OPTION1);

                        // 向所有客户端广播 vote_cast 事件，让发起人面板切换为“已投票”状态
                        var voteCastEvent = NativeAPI.CreateEvent("vote_cast", true);
                        NativeAPI.SetEventInt(voteCastEvent, "team", callerPlayer.TeamNum);
                        NativeAPI.SetEventInt(voteCastEvent, "entityid", (int)callerPlayer.Index);
                        NativeAPI.SetEventInt(voteCastEvent, "userid", callerPlayer.UserId ?? -1);
                        NativeAPI.SetEventInt(voteCastEvent, "vote_option", (int)CastVote.VOTE_OPTION1);
                        NativeAPI.FireEvent(voteCastEvent, false);

                        UpdateVoteCounts();
                        CheckForEarlyVoteClose();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[AutoCallerVote Error] {ex.Message}");
                    }
                });
            }
        }

        int voteNum = m_iVoteCount;
        new CounterStrikeSharp.API.Modules.Timers.Timer(flDuration, () =>
        {
            try
            {
                if (voteNum == m_iVoteCount && m_bIsVoteInProgress)
                    EndVote(YesNoVoteEndReason.VoteEnd_TimeUp);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[VoteTimer Error] {ex.Message}");
            }
        });

        return true;
    }

    /// <summary>
    /// Start a new Yes/No vote for all players.
    /// </summary>
    public bool SendYesNoVoteToAll(float flDuration, int iCaller, string sVoteTitle, string sDetailStr, YesNoVoteResult resultCallback, YesNoVoteHandler? handler = null)
    {
        CurrentVotefilter.Clear();
        foreach (var player in Utilities.GetPlayers().Where(p => p != null && p.IsValid && !p.IsBot && !p.IsHLTV && p.Connected == PlayerConnectedState.Connected))
        {
            CurrentVotefilter.Add(player);
        }

        return SendYesNoVote(flDuration, iCaller, sVoteTitle, sDetailStr, CurrentVotefilter, resultCallback, handler);
    }

    /// <summary>
    /// Sends a user message to start the vote.
    /// </summary>
    private void SendVoteStartUM(RecipientFilter pFilter)
    {
        try
        {
            UserMessage voteStart = UserMessage.FromId(346); // CS_UM_VoteStart = 346
            voteStart.SetInt("team", -1);
            voteStart.SetInt("player_slot", m_iCurrentVoteCaller);
            voteStart.SetInt("vote_type", vote_type_int);
            voteStart.SetString("disp_str", m_szCurrentVoteTitle);
            voteStart.SetString("details_str", m_szCurrentVoteDetailStr);
            voteStart.SetBool("is_yes_no_vote", true);

            voteStart.Send(pFilter);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SendVoteStartUM Error] {ex.Message}");
        }
    }

    /// <summary>
    /// Initializes the voters for the current vote.
    /// </summary>
    private void InitVoters(RecipientFilter pFilter)
    {
        m_iVoterCount = 0;
        for (int i = 0; i < VoteConstants.MAXPLAYERS; i++)
        {
            m_iVoters[i] = -1;
        }

        for (int i = 0; i < pFilter.Count; i++)
        {
            int slot = pFilter[i].Slot;
            if (slot >= 0 && slot < VoteConstants.MAXPLAYERS)
            {
                m_iVoters[m_iVoterCount] = slot;
                m_iVoterCount++;
            }
        }
    }

    /// <summary>
    /// Checks if the vote can be closed early based on the number of votes cast.
    /// </summary>
    private void CheckForEarlyVoteClose()
{
    if (VoteController == null || !m_bIsVoteInProgress) return;

    int yesVotes = VoteController.VoteOptionCount[(int)CastVote.VOTE_OPTION1];
    int noVotes  = VoteController.VoteOptionCount[(int)CastVote.VOTE_OPTION2];
    int totalVotes = yesVotes + noVotes;

    Console.WriteLine($"[EarlyCheck] Yes={yesVotes} No={noVotes} Total={totalVotes} / Need={m_iVoterCount}");

    if (totalVotes >= m_iVoterCount)
    {
        Server.NextFrame(() => EndVote(YesNoVoteEndReason.VoteEnd_AllVotes));
        return;
    }

    if (m_iEarlyPassYesVotes > 0 && yesVotes >= m_iEarlyPassYesVotes)
    {
        Server.NextFrame(() => EndVote(YesNoVoteEndReason.VoteEnd_AllVotes));
    }
}

    /// <summary>
    /// Cancels the current vote.
    /// </summary>
    public void CancelVote()
    {
        if (!m_bIsVoteInProgress)
            return;

        EndVote(YesNoVoteEndReason.VoteEnd_Cancelled);
    }

    /// <summary>
    /// Ends the current vote with the specified reason.
    /// </summary>
    private void EndVote(YesNoVoteEndReason reason)
    {
        if (!m_bIsVoteInProgress)
            return;

        m_bIsVoteInProgress = false;

        switch (reason)
        {
            case YesNoVoteEndReason.VoteEnd_AllVotes:
                Console.WriteLine($"[Vote Ending] [id:{m_iVoteCount}] All possible players voted.");
                break;
            case YesNoVoteEndReason.VoteEnd_TimeUp:
                Console.WriteLine($"[Vote Ending] [id:{m_iVoteCount}] Time ran out.");
                break;
            case YesNoVoteEndReason.VoteEnd_Cancelled:
                Console.WriteLine($"[Vote Ending] [id:{m_iVoteCount}] The vote has been cancelled.");
                break;
        }

        if (m_iVoteCount == 99)
            m_iVoteCount = 0;
        else
            m_iVoteCount++;

        m_VoteHandler?.Invoke(YesNoVoteAction.VoteAction_End, (int)reason, 0);

        if (VoteController == null)
        {
            SendVoteFailed(reason);
            return;
        }

        if (m_VoteResult == null || reason == YesNoVoteEndReason.VoteEnd_Cancelled)
        {
            SendVoteFailed(reason);
            VoteController.ActiveIssueIndex = -1;
            return;
        }

        YesNoVoteInfo info = new YesNoVoteInfo
        {
            num_clients = m_iVoterCount,
            yes_votes = VoteController.VoteOptionCount[(int)CastVote.VOTE_OPTION1],
            no_votes = VoteController.VoteOptionCount[(int)CastVote.VOTE_OPTION2]
        };
        info.num_votes = info.yes_votes + info.no_votes;

        for (int i = 0; i < m_iVoterCount; i++)
        {
            int slot = m_iVoters[i];
            if (slot >= 0 && slot < VoteConstants.MAXPLAYERS)
            {
                info.clientInfo[i] = (slot, VoteController.VotesCast[slot]);
            }
            else
            {
                info.clientInfo[i] = (-1, -1);
            }
        }

        bool passed = false;
        try
        {
            passed = m_VoteResult(info);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[VoteResult Error] {ex.Message}");
        }

        VoteController.ActiveIssueIndex = -1;

        if (passed)
            SendVotePassed(votePassedMessage, votePassedChatMessage);
        else
            SendVoteFailed(reason);
    }

    /// <summary>
    /// Sends a user message indicating that the vote failed.
    /// </summary>
    private void SendVoteFailed(YesNoVoteEndReason reason)
    {
        try
        {
            var filter = GetValidVoteFilter();
            if (filter.Count <= 0) return;

            UserMessage voteFailed = UserMessage.FromId(348); // CS_UM_VoteFailed = 348
            voteFailed.SetInt("team", -1);
            voteFailed.SetInt("reason", (int)reason);
            voteFailed.Send(filter);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SendVoteFailed Error] {ex.Message}");
        }
    }

    /// <summary>
    /// Sends a user message indicating that the vote passed.
    /// </summary>
    private void SendVotePassed(string disp_str = "#SFUI_Vote_None", string details_str = "")
    {
        try
        {
            var filter = GetValidVoteFilter();
            if (filter.Count <= 0) return;

            UserMessage votePass = UserMessage.FromId(347); // CS_UM_VotePass = 347
            votePass.SetInt("team", -1);
            votePass.SetInt("vote_type", vote_type_int);
            votePass.SetString("disp_str", disp_str);
            votePass.SetString("details_str", details_str);
            votePass.Send(filter);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SendVotePassed Error] {ex.Message}");
        }
    }

    /// <summary>
    /// 获取当前仍在线且在投票池内的玩家过滤器，避免发给已离线玩家或非目标队伍
    /// </summary>
    private RecipientFilter GetValidVoteFilter()
    {
        RecipientFilter pFilter = new RecipientFilter();
        for (int i = 0; i < m_iVoterCount; i++)
        {
            int slot = m_iVoters[i];
            if (slot < 0 || slot >= VoteConstants.MAXPLAYERS) continue;

            var player = Utilities.GetPlayerFromSlot(slot);
            if (player != null && player.IsValid && !player.IsBot && !player.IsHLTV && player.Connected == PlayerConnectedState.Connected)
            {
                pFilter.Add(player);
            }
        }
        return pFilter;
    }

    private void RegisterCommands(BasePlugin basePlugin)
    {
        basePlugin.AddCommand("css_cancelvote", "Cancel the current vote.", OnCancelVoteCMD);
        basePlugin.AddCommand("css_revote", "Change your vote in the ongoing vote.", OnReVoteCMD);
    }

    [RequiresPermissions("@css/root")]
    public void OnCancelVoteCMD(CCSPlayerController? player, CommandInfo info)
    {
        if (player == null || !player.IsValid)
            return;

        if (!m_bIsVoteInProgress)
        {
            player.PrintToChat($" {ChatColors.DarkRed}No vote is currently in progress.");
            return;
        }
        Console.WriteLine($"[Vote Cancel] Vote has been cancelled.");
        CancelVote();
    }

    public void OnReVoteCMD(CCSPlayerController? player, CommandInfo info)
    {
        if (player == null || !player.IsValid)
            return;

        if (!m_bIsVoteInProgress)
        {
            player.PrintToChat($" {ChatColors.DarkRed}No vote is currently in progress.");
            return;
        }

        RedrawVoteToClient(player.Slot);
    }
}