using System;

namespace ReCam.PauseSupport
{
    internal sealed class Words
    {
        internal static readonly string[] Codes = { "auto", "zh-cn", "en", "zh-tw", "ja", "ru", "de", "es", "fr", "it", "pt", "ko", "pl" };
        internal readonly string Name, Auto, Language, Shortcut, Reset, Listen, Live, Frozen, Pause, Resume;

        Words(string name, string auto, string language, string shortcut, string reset, string listen,
              string live, string frozen, string pause, string resume)
        {
            Name = name; Auto = auto; Language = language; Shortcut = shortcut; Reset = reset;
            Listen = listen; Live = live; Frozen = frozen; Pause = pause; Resume = resume;
        }

        static readonly Words[] All = {
            null,
            new Words("简体中文","跟随游戏","语言","快捷键","重置","请按键，Esc 取消","模拟中","物理已暂停","暂停物理模拟","恢复物理模拟"),
            new Words("English","Auto","Language","Shortcut","Reset","Press a key · Esc to cancel","Running","Physics paused","Pause physics","Resume physics"),
            new Words("繁體中文","跟隨遊戲","語言","快捷鍵","重設","請按鍵，Esc 取消","模擬中","物理已暫停","暫停物理模擬","恢復物理模擬"),
            new Words("日本語","自動","言語","ショートカット","リセット","キーを押す · Esc で取消","実行中","物理停止中","物理演算を停止","物理演算を再開"),
            new Words("Русский","Авто","Язык","Клавиша","Сброс","Нажмите клавишу · Esc","Работает","Пауза физики","Приостановить физику","Возобновить физику"),
            new Words("Deutsch","Automatisch","Sprache","Taste","Standard","Taste drücken · Esc","Aktiv","Physik pausiert","Physik pausieren","Physik fortsetzen"),
            new Words("Español","Automático","Idioma","Atajo","Restaurar","Pulsa una tecla · Esc","En marcha","Física en pausa","Pausar la física","Reanudar la física"),
            new Words("Français","Auto","Langue","Raccourci","Par défaut","Appuyez sur une touche · Esc","En cours","Physique en pause","Suspendre la physique","Reprendre la physique"),
            new Words("Italiano","Automatico","Lingua","Tasto","Ripristina","Premi un tasto · Esc","In corso","Fisica in pausa","Sospendi la fisica","Riprendi la fisica"),
            new Words("Português","Automático","Idioma","Atalho","Redefinir","Pressione uma tecla · Esc","Em curso","Física em pausa","Pausar a física","Retomar a física"),
            new Words("한국어","자동","언어","단축키","초기화","키 입력 · Esc 취소","실행 중","물리 일시 정지","물리 일시 정지","물리 재개"),
            new Words("Polski","Automatycznie","Język","Skrót","Przywróć","Naciśnij klawisz · Esc","W toku","Fizyka wstrzymana","Wstrzymaj fizykę","Wznów fizykę")
        };

        internal static Words Resolve(int index, string game)
        {
            if (index > 0 && index < All.Length) return All[index];
            string tag = (game ?? "").Replace('_','-').ToLowerInvariant();
            if (tag.StartsWith("zh")) return All[tag.Contains("hant") || tag == "zh-tw" || tag == "zh-hk" || tag == "zh-mo" ? 3 : 1];
            int match = Array.IndexOf(Codes, tag.Split('-')[0]);
            return All[match > 0 ? match : 2];
        }
    }
}
