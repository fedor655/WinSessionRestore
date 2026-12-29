using System;
using System.Collections.Generic;
using System.Globalization;

namespace SessionRestore
{
    /// <summary>
    /// Everything the user can read, in every supported language.
    ///
    /// To add a language: append its code and name to Codes and Names, add one more
    /// column to every Add(...) line below, and give it a plural rule in PluralForm.
    /// </summary>
    internal static class L
    {
        public static readonly string[] Codes = new string[] { "ru", "en", "zh" };
        public static readonly string[] Names = new string[] { "Русский", "English", "简体中文" };

        private static readonly string[] Cultures = new string[] { "ru-RU", "en-US", "zh-CN" };
        private const int English = 1;

        private static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>();
        private static int _index = English;

        /// <summary>Raised after the language has changed, so open windows can redraw their text.</summary>
        public static event EventHandler Changed;

        public static string Code { get { return Codes[_index]; } }

        public static CultureInfo Culture
        {
            get
            {
                try { return CultureInfo.GetCultureInfo(Cultures[_index]); }
                catch { return CultureInfo.InvariantCulture; }
            }
        }

        /// <summary>Switches the language. Null, empty or unknown means "same as Windows".</summary>
        public static void Use(string code)
        {
            int index = IndexOf(code);
            if (index < 0) index = IndexOf(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
            if (index < 0) index = English;
            if (index == _index) return;
            _index = index;
            EventHandler handler = Changed;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        public static int IndexOf(string code)
        {
            if (string.IsNullOrEmpty(code)) return -1;
            return Array.IndexOf(Codes, code.ToLowerInvariant());
        }

        public static string T(string key)
        {
            string[] row;
            if (!Table.TryGetValue(key, out row)) return key;
            return row[_index];
        }

        public static string T(string key, params object[] args)
        {
            return string.Format(Culture, T(key), args);
        }

        /// <summary>A counted phrase: the forms are separated by "|" in the table.</summary>
        public static string N(string key, int count)
        {
            string[] forms = T(key).Split('|');
            int form = Math.Min(PluralForm(count), forms.Length - 1);
            return string.Format(Culture, forms[form], count);
        }

        private static int PluralForm(int count)
        {
            switch (Codes[_index])
            {
                case "ru":
                    int mod100 = count % 100, mod10 = count % 10;
                    if (mod100 >= 11 && mod100 <= 14) return 2;
                    if (mod10 == 1) return 0;
                    return mod10 >= 2 && mod10 <= 4 ? 1 : 2;
                case "zh":
                    return 0;
                default:
                    return count == 1 ? 0 : 1;
            }
        }

        /// <summary>"today, 01:31" - how a person would name a recent moment.</summary>
        public static string When(DateTime moment)
        {
            string time = moment.ToString("HH:mm", CultureInfo.InvariantCulture);
            DateTime today = DateTime.Now.Date;
            if (moment.Date == today) return T("time.today", time);
            if (moment.Date == today.AddDays(-1)) return T("time.yesterday", time);
            return moment.ToString(T(moment.Year == today.Year ? "time.date" : "time.dateYear"), Culture);
        }

        private static void Add(string key, params string[] texts)
        {
            Table.Add(key, texts);
        }

        static L()
        {
            // -------------------------------------------------------------- common
            Add("app.tagline",
                "Возвращает окна и вкладки после перезагрузки",
                "Brings your windows and tabs back after a restart",
                "重启后恢复窗口和标签页");
            Add("common.cancel", "Отмена", "Cancel", "取消");
            Add("common.save", "Сохранить", "Save", "保存");
            Add("common.error", "Ошибка: {0}", "Error: {0}", "错误：{0}");

            Add("time.today", "сегодня в {0}", "today, {0}", "今天 {0}");
            Add("time.yesterday", "вчера в {0}", "yesterday, {0}", "昨天 {0}");
            Add("time.date", "d MMMM 'в' HH:mm", "MMM d, HH:mm", "M月d日 HH:mm");
            Add("time.dateYear", "d MMMM yyyy 'в' HH:mm", "MMM d yyyy, HH:mm", "yyyy年M月d日 HH:mm");
            Add("time.daysAgo",
                "{0} день назад|{0} дня назад|{0} дней назад",
                "{0} day ago|{0} days ago",
                "{0} 天前");

            Add("count.apps",
                "{0} программа|{0} программы|{0} программ",
                "{0} app|{0} apps",
                "{0} 个程序");
            Add("count.tabs",
                "{0} вкладка|{0} вкладки|{0} вкладок",
                "{0} tab|{0} tabs",
                "{0} 个标签页");
            // Same nouns after a verb: "open one tab". Russian changes the ending.
            Add("open.apps",
                "{0} программу|{0} программы|{0} программ",
                "{0} app|{0} apps",
                "{0} 个程序");
            Add("open.tabs",
                "{0} вкладку|{0} вкладки|{0} вкладок",
                "{0} tab|{0} tabs",
                "{0} 个标签页");

            // --------------------------------------------------------- main window
            Add("main.title", "Вернуть окна и вкладки", "Bring back windows and tabs", "恢复窗口和标签页");
            Add("main.asOf", "Как было", "As of", "恢复到");
            Add("main.asOfHint", "Выбрать другое время", "Choose another time", "选择其他时间");
            Add("main.settings", "Настройки", "Settings", "设置");
            Add("main.apps", "Программы", "Apps", "程序");
            Add("main.tabs", "Вкладки браузера", "Browser tabs", "浏览器标签页");
            Add("main.openBoth", "Открыть {0} и {1}", "Open {0} and {1}", "打开 {0}和 {1}");
            Add("main.openOne", "Открыть {0}", "Open {0}", "打开 {0}");
            Add("main.openNothing", "Ничего не выбрано", "Nothing selected", "未选择任何内容");
            Add("main.saveNow", "Запомнить то, что открыто сейчас", "Save what is open now", "保存当前打开的内容");
            Add("main.saving", "Запоминаю…", "Saving…", "正在保存…");
            Add("main.saved", "Запомнил: {0}.", "Saved: {0}.", "已保存：{0}。");
            Add("main.saveFailed", "Не получилось запомнить: {0}", "Could not save: {0}", "无法保存：{0}");
            Add("main.emptyTitle", "Пока ничего не сохранено", "Nothing saved yet", "还没有保存的内容");
            Add("main.emptyText",
                "Нажмите кнопку ниже — программа запомнит всё, что сейчас открыто.",
                "Press the button below to save everything that is open now.",
                "点击下方按钮，保存当前打开的所有内容。");
            Add("main.emptySnapshot",
                "В это время ничего не было открыто",
                "Nothing was open at that time",
                "当时没有打开任何内容");
            Add("main.done",
                "Готово. Программ открыто: {0}, вкладок: {1}.",
                "Done. Apps opened: {0}, tabs: {1}.",
                "完成。已打开程序：{0}，标签页：{1}。");
            Add("main.doneAlready", " Уже были открыты: {0}.", " Already open: {0}.", " 已在运行：{0}。");
            Add("main.doneFailed", " Не открылись: {0}.", " Could not open: {0}.", " 无法打开：{0}。");

            Add("row.folder", "Папка", "Folder", "文件夹");
            Add("row.cannotOpen", "Открыть не получится", "Can't be opened", "无法打开");
            Add("row.pinned", "закреплена", "pinned", "已固定");
            Add("row.expand", "Показать вкладки", "Show tabs", "显示标签页");

            Add("reason.shutdown", "перед выключением", "before shutdown", "关机前");
            Add("reason.logon", "при запуске программы", "when the app started", "程序启动时");
            Add("reason.periodic", "", "", "");
            Add("reason.manual", "сохранено вручную", "saved by you", "手动保存");
            Add("reason.install", "при установке", "during setup", "安装时");

            // ------------------------------------------------------------ progress
            Add("run.looking", "Смотрю, что уже открыто…", "Checking what is already open…", "正在检查已打开的内容…");
            Add("run.starting", "Открываю: {0}", "Opening: {0}", "正在打开：{0}");
            Add("run.browser", "{0}: возвращаю вкладки…", "{0}: restoring tabs…", "{0}：正在恢复标签页…");
            Add("run.browserWindow", "{0}: окно {1} из {2}", "{0}: window {1} of {2}", "{0}：窗口 {1}/{2}");
            Add("run.placing", "Расставляю окна по местам…", "Putting windows in place…", "正在还原窗口位置…");
            Add("run.done", "Готово", "Done", "完成");

            // ------------------------------------------------------------ settings
            Add("set.language", "Язык", "Language", "语言");
            Add("set.languageAuto", "Как в Windows", "Same as Windows", "跟随 Windows");
            Add("set.autostart", "Запускать вместе с Windows", "Start with Windows", "随 Windows 启动");
            Add("set.autostartHint",
                "Без этого окна не будут запоминаться сами",
                "Needed to save your windows automatically",
                "自动保存窗口需要此选项");
            Add("set.shutdown", "Запоминать окна перед выключением", "Save windows before shutdown", "关机前保存窗口");
            Add("set.positions", "Ставить окна на прежние места", "Put windows back where they were", "将窗口还原到原来的位置");
            Add("set.native", "Возвращать вкладки силами браузера", "Let the browser restore its tabs", "由浏览器恢复标签页");
            Add("set.nativeHint",
                "Сохраняет порядок вкладок и историю переходов",
                "Keeps tab order and page history",
                "保留标签页顺序和浏览历史");
            Add("set.interval", "Запоминать каждые, минут", "Save every, minutes", "保存间隔（分钟）");
            Add("set.keep", "Сколько последних записей хранить", "Number of saves to keep", "保留的记录数量");
            Add("set.openFolder", "Открыть папку с записями", "Open the data folder", "打开数据文件夹");

            // ---------------------------------------------------------------- tray
            Add("tray.tip",
                "SessionRestore запоминает открытые окна",
                "SessionRestore is saving your windows",
                "SessionRestore 正在保存窗口");
            Add("tray.open", "Вернуть окна и вкладки", "Bring back windows and tabs", "恢复窗口和标签页");
            Add("tray.exit", "Выход", "Exit", "退出");

            // --------------------------------------------------------------- setup
            Add("setup.title", "Установка SessionRestore", "SessionRestore Setup", "安装 SessionRestore");
            Add("setup.folder", "Папка", "Folder", "文件夹");
            Add("setup.browse", "Изменить", "Change", "更改");
            Add("setup.browseTitle", "Выберите папку для установки", "Choose the installation folder", "选择安装文件夹");
            Add("setup.shortcut", "Ярлык на рабочем столе", "Desktop shortcut", "桌面快捷方式");
            Add("setup.startNow", "Запустить после установки", "Start after setup", "安装后启动");
            Add("setup.note",
                "Права администратора не нужны",
                "No administrator rights needed",
                "无需管理员权限");
            Add("setup.install", "Установить", "Install", "安装");
            Add("setup.update", "Обновить", "Update", "更新");
            Add("setup.uninstall", "Удалить программу", "Uninstall", "卸载");
            Add("setup.already", "Программа уже установлена", "Already installed", "已安装");
            Add("setup.installed",
                "Установлено. Значок — рядом с часами.",
                "Installed. Look for the icon next to the clock.",
                "安装完成。图标位于时钟旁边。");
            Add("setup.removed", "Программа удалена", "Uninstalled", "已卸载");
            Add("setup.askKeep",
                "Удалить и сохранённые записи об окнах?",
                "Delete the saved window records too?",
                "是否同时删除已保存的窗口记录？");
            Add("setup.askKeepText",
                "Если оставить, они пригодятся при новой установке.",
                "If kept, they will be there when you install again.",
                "如果保留，重新安装后仍可使用。");
            Add("setup.keepData", "Оставить", "Keep", "保留");
            Add("setup.deleteData", "Удалить всё", "Delete everything", "全部删除");
            Add("setup.stopping", "Закрываю запущенную копию…", "Closing the running copy…", "正在关闭运行中的程序…");
            Add("setup.copying", "Копирую файлы…", "Copying files…", "正在复制文件…");
            Add("setup.settings", "Сохраняю настройки…", "Saving settings…", "正在保存设置…");
            Add("setup.shortcuts", "Создаю ярлыки…", "Creating shortcuts…", "正在创建快捷方式…");
            Add("setup.firstSave", "Запоминаю открытые окна…", "Saving open windows…", "正在保存打开的窗口…");
            Add("setup.starting", "Запускаю программу…", "Starting the app…", "正在启动程序…");
            Add("setup.removing", "Удаляю файлы…", "Removing files…", "正在删除文件…");
            Add("setup.missingApp", "Не найден файл {0}", "File not found: {0}", "找不到文件 {0}");

            // -------------------------------------------------------- command line
            Add("cli.window", "открыть окно программы", "open the window", "打开程序窗口");
            Add("cli.tray", "работать в фоне (автозапуск)", "run in the background (autostart)", "在后台运行（自动启动）");
            Add("cli.snapshot", "записать снимок и выйти", "save a snapshot and exit", "保存快照并退出");
            Add("cli.reason", "пометка для снимка", "label for the snapshot", "快照标签");
            Add("cli.restore", "восстановить последний снимок", "restore the latest snapshot", "恢复最近的快照");
            Add("cli.mode", "что именно восстановить", "what to restore", "要恢复的内容");
            Add("cli.path", "взять конкретный снимок", "use a specific snapshot", "使用指定的快照");
            Add("cli.dryRun", "показать план, ничего не запуская", "show the plan without opening anything", "仅显示计划，不打开任何内容");
            Add("cli.nothingToSave",
                "Нечего сохранять — открытых окон и вкладок не найдено.",
                "Nothing to save: no open windows or tabs found.",
                "没有可保存的内容：未找到打开的窗口或标签页。");
            Add("cli.saved", "Снимок сохранён: {0}", "Snapshot saved: {0}", "快照已保存：{0}");
            Add("cli.savedCounts",
                "  окон программ: {0}, вкладок браузера: {1}",
                "  app windows: {0}, browser tabs: {1}",
                "  程序窗口：{0}，浏览器标签页：{1}");
            Add("cli.noSnapshots", "Снимков ещё нет.", "No snapshots yet.", "还没有快照。");
            Add("cli.unreadable", "Не удалось прочитать снимок: {0}", "Could not read the snapshot: {0}", "无法读取快照：{0}");
            Add("cli.restoring",
                "Восстанавливаю из {0} (режим: {1})",
                "Restoring from {0} (mode: {1})",
                "正在从 {0} 恢复（模式：{1}）");
            Add("cli.restoringDry",
                "Пробный прогон из {0} (режим: {1})",
                "Dry run from {0} (mode: {1})",
                "从 {0} 试运行（模式：{1}）");
            Add("cli.resultApps",
                "  программы: {0}, уже открыто: {1}, ошибок: {2}",
                "  apps: {0}, already open: {1}, failed: {2}",
                "  程序：{0}，已在运行：{1}，失败：{2}");
            Add("cli.resultBrowser",
                "  браузер: окон {0}, вкладок {1}",
                "  browser: windows {0}, tabs {1}",
                "  浏览器：窗口 {0}，标签页 {1}");
            Add("cli.dryDone",
                "Это был пробный прогон — ничего не запускалось.",
                "This was a dry run: nothing was opened.",
                "这是试运行，没有打开任何内容。");
            Add("cli.noteNative",
                "{0} / {1}: штатное восстановление, {2} окон, {3} вкладок",
                "{0} / {1}: browser's own restore, {2} windows, {3} tabs",
                "{0} / {1}：浏览器自带恢复，{2} 个窗口，{3} 个标签页");
            Add("cli.noteWindow",
                "{0} / {1}: окно из {2} вкладок, первая — {3}",
                "{0} / {1}: window with {2} tabs, first: {3}",
                "{0} / {1}：窗口含 {2} 个标签页，第一个：{3}");
            Add("cli.nothingToStart", "(нечего запускать)", "(nothing to start)", "（没有可启动的内容）");
        }
    }
}
