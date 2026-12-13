using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace AstralPartySimpleStats
{
    // Also compiled into the Framework installer; keep compatible with C# 5.
    internal static class L
    {
        internal static readonly string[] Codes = { "ko", "en", "zh-CN", "zh-TW", "ja" };
        internal static readonly string[] Names = { "한국어", "English", "简体中文", "繁體中文", "日本語" };
        internal static string Language = "ko";
        internal static string Resolve(string requested, string automatic)
        {
            var code = string.IsNullOrWhiteSpace(requested) || requested.Equals("Auto", StringComparison.OrdinalIgnoreCase) ? automatic : requested;
            code = (code ?? "en").Replace('_', '-').ToLowerInvariant();
            if (code.StartsWith("ko")) return "ko";
            if (code.StartsWith("ja")) return "ja";
            if (code.StartsWith("zh")) return code.Contains("tw") || code.Contains("hk") || code.Contains("mo") || code.Contains("hant") ? "zh-TW" : "zh-CN";
            return "en";
        }
        [DllImport("kernel32.dll")] private static extern ushort GetUserDefaultUILanguage();
        internal static void Configure(string value)
        {
            var automatic = CultureInfo.CurrentUICulture.Name;
            try { automatic = CultureInfo.GetCultureInfo(GetUserDefaultUILanguage()).Name; }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (CultureNotFoundException) { }
            Language = Resolve(value, automatic);
        }
        internal static string T(string key)
        {
            if (!Text.ContainsKey(key)) return key;
            var values = Text[key];
            var index = Array.IndexOf(Codes, Language);
            return values[index < 0 ? 1 : index];
        }
        internal static string Result(string value, bool compact)
        {
            if (value == "승") return T(compact ? "win.short" : "win");
            if (value == "패") return T(compact ? "loss.short" : "loss");
            if (value == "2위") return T("rank2");
            if (value == "3위") return T("rank3");
            if (value == "4위") return T("rank4");
            return value;
        }
        internal static string Character(string value)
        {
            if (value == "미상") return T("unknown");
            return value.StartsWith("캐릭터 ", StringComparison.Ordinal) ? T("character") + value.Substring(3) : value;
        }
        internal static readonly Dictionary<string, string[]> Text = new Dictionary<string, string[]>
        {
            { "winrate", new[] { "승률", "Win rate", "胜率", "勝率", "勝率" } },
            { "likes", new[] { "좋아요", "Likes", "点赞", "讚", "いいね" } },
            { "manner", new[] { "매너", "Conduct", "信誉", "信譽", "マナー" } },
            { "unavailable", new[] { "확인 불가", "Unavailable", "无法查看", "無法查看", "確認不可" } },
            { "private", new[] { "비공개", "Private", "不公开", "不公開", "非公開" } },
            { "recent", new[] { "최근", "Recent", "最近", "最近", "直近" } },
            { "no.records", new[] { "기록 없음", "No records", "暂无记录", "暫無紀錄", "記録なし" } },
            { "show", new[] { "유저정보 표시", "Show player info", "显示玩家信息", "顯示玩家資訊", "ユーザー情報を表示" } },
            { "hide", new[] { "유저정보 숨김", "Hide player info", "隐藏玩家信息", "隱藏玩家資訊", "ユーザー情報を非表示" } },
            { "names", new[] { "캐릭터: 이름", "Character: name", "角色：名字", "角色：名字", "キャラ：名前" } },
            { "titles", new[] { "캐릭터: 이명", "Character: title", "角色：称号", "角色：稱號", "キャラ：異名" } },
            { "close.room", new[] { "[방 닫기]", "[Close room]", "[解散房间]", "[解散房間]", "[部屋を閉じる]" } },
            { "leave.room", new[] { "[방 나가기]", "[Leave]", "[离开房间]", "[離開房間]", "[退出]" } },
            { "friend", new[] { "친구:", "Friend:", "好友：", "好友：", "友達：" } },
            { "add", new[] { "[등록]", "[Add]", "[添加]", "[新增]", "[追加]" } },
            { "block", new[] { "[차단]", "[Block]", "[屏蔽]", "[封鎖]", "[ブロック]" } },
            { "kick", new[] { "[내보내기]", "[Kick]", "[移出]", "[移出]", "[退出させる]" } },
            { "newest", new[] { "최신순", "Newest", "最新", "最新", "新しい順" } },
            { "win", new[] { "승", "Win", "胜", "勝", "勝利" } },
            { "loss", new[] { "패", "Loss", "负", "敗", "敗北" } },
            { "win.short", new[] { "승", "W", "胜", "勝", "勝" } },
            { "loss.short", new[] { "패", "L", "负", "敗", "敗" } },
            { "rank2", new[] { "2위", "2nd", "第2名", "第2名", "2位" } },
            { "rank3", new[] { "3위", "3rd", "第3名", "第3名", "3位" } },
            { "rank4", new[] { "4위", "4th", "第4名", "第4名", "4位" } },
            { "unknown", new[] { "미상", "Unknown", "未知", "未知", "不明" } },
            { "character", new[] { "캐릭터", "Character", "角色", "角色", "キャラ" } },
            { "setup", new[] { "설치", "Setup", "安装", "安裝", "セットアップ" } },
            { "browse", new[] { "찾아보기", "Browse", "浏览", "瀏覽", "参照" } },
            { "install", new[] { "설치 / 업데이트", "Install / Update", "安装 / 更新", "安裝 / 更新", "インストール / 更新" } },
            { "intro", new[] { "Steam INT 게임 폴더를 선택하세요.\r\nBepInEx 6 IL2CPP가 필요하며 기존 설정은 유지됩니다.", "Select your Steam INT game folder.\r\nRequires BepInEx 6 IL2CPP. Existing settings are preserved.", "请选择 Steam INT 游戏文件夹。\r\n需要 BepInEx 6 IL2CPP。现有设置将保留。", "請選擇 Steam INT 遊戲資料夾。\r\n需要 BepInEx 6 IL2CPP。現有設定將保留。", "Steam INT版のゲームフォルダーを選択してください。\r\nBepInEx 6 IL2CPPが必要です。既存の設定は保持されます。" } },
            { "cleanup.hint", new[] { "게임을 완전히 종료 후 실행해 주세요.", "Please close the game completely before running the installer.", "请完全退出游戏后再运行安装程序。", "請完全關閉遊戲後再執行安裝程式。", "ゲームを完全に終了してから実行してください。" } },
            { "folder.hint", new[] { "AstralParty_INT.exe가 있는 폴더", "Folder containing AstralParty_INT.exe", "包含 AstralParty_INT.exe 的文件夹", "包含 AstralParty_INT.exe 的資料夾", "AstralParty_INT.exeのあるフォルダー" } },
            { "done", new[] { "설치 완료", "Installation complete", "安装完成", "安裝完成", "インストール完了" } },
            { "error.cleanup", new[] { "설치는 완료되었으나 기존 백업 삭제에 실패했습니다", "Installed, but old backup removal failed", "安装已完成，但删除旧备份失败", "安裝已完成，但刪除舊備份失敗", "インストールは完了しましたが古いバックアップの削除に失敗しました" } },
            { "check", new[] { "설치 확인", "Setup", "安装检查", "安裝檢查", "インストール確認" } },
            { "error.folder", new[] { "AstralParty_INT.exe가 있는 INT 게임 폴더를 선택하세요.", "Select the INT game folder containing AstralParty_INT.exe.", "请选择包含 AstralParty_INT.exe 的 INT 游戏文件夹。", "請選擇包含 AstralParty_INT.exe 的 INT 遊戲資料夾。", "AstralParty_INT.exeのあるINT版フォルダーを選択してください。" } },
            { "error.bep", new[] { "BepInEx 6 IL2CPP를 먼저 설치하세요.", "Install BepInEx 6 IL2CPP first.", "请先安装 BepInEx 6 IL2CPP。", "請先安裝 BepInEx 6 IL2CPP。", "先にBepInEx 6 IL2CPPをインストールしてください。" } },
            { "error.version", new[] { "BepInEx 6이 필요합니다.", "BepInEx 6 is required.", "需要 BepInEx 6。", "需要 BepInEx 6。", "BepInEx 6が必要です。" } },
            { "error.first", new[] { "BepInEx 설치 후 게임을 한 번 실행하고 종료하세요.", "Run the game once after installing BepInEx, then close it.", "安装 BepInEx 后请启动一次游戏，然后退出。", "安裝 BepInEx 後請啟動一次遊戲，然後關閉。", "BepInEx導入後に一度ゲームを起動し、終了してください。" } },
            { "error.running", new[] { "게임을 완전히 종료한 뒤 설치하세요.", "Close the game completely before installing.", "请完全退出游戏后安装。", "請完全關閉遊戲後安裝。", "ゲームを完全に終了してからインストールしてください。" } },
            { "error.hash", new[] { "설치 파일 무결성 확인에 실패했습니다.", "Installer payload integrity check failed.", "安装文件完整性检查失败。", "安裝檔案完整性檢查失敗。", "インストールデータの整合性確認に失敗しました。" } },
            { "error.plugin", new[] { "플러그인 버전이 올바르지 않습니다.", "The plugin version is invalid.", "插件版本无效。", "外掛版本無效。", "プラグインのバージョンが正しくありません。" } },
            { "error.verify", new[] { "설치 결과 확인에 실패했습니다.", "Installed file verification failed.", "安装结果验证失败。", "安裝結果驗證失敗。", "インストール結果の確認に失敗しました。" } },
            { "error.link", new[] { "연결된 폴더/DLL은 지원하지 않습니다", "Linked folders/DLLs are not supported", "不支持链接文件夹/DLL", "不支援連結資料夾/DLL", "リンクされたフォルダー/DLLには対応していません" } },
            { "error.admin", new[] { "설치 프로그램을 관리자 권한으로 실행해 주세요.", "Run the installer as administrator.", "请以管理员身份运行安装程序。", "請以系統管理員身分執行安裝程式。", "管理者としてセットアップを実行してください。" } }
        };
    }
}
