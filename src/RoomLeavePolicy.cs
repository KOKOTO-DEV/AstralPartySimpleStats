namespace AstralPartySimpleStats;

internal enum RoomLeaveRoute { Blocked, WaitingRoom, Logout }

internal static class RoomLeavePolicy
{
    public static RoomLeaveRoute Route(string panel) => panel switch
    {
        "RoomWaitPanel" => RoomLeaveRoute.WaitingRoom,
        "RoomHeroPanel" => RoomLeaveRoute.Logout,
        _ => RoomLeaveRoute.Blocked
    };

    public static bool AllowsRoomRpc(string panel) => Route(panel) == RoomLeaveRoute.WaitingRoom;

}
