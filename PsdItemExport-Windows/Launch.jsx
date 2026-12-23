#target photoshop
(function(){
    var dir = File($.fileName).parent.fsName;
    var program = File(dir + "/ItemExport.exe");
    var request = File(dir + "/current.txt");
    var path = "";
    if (app.documents.length) {
        var doc = app.activeDocument;
        if (!doc.saved || !/\.psd$/i.test(doc.name)) {
            alert("请先将当前文档保存为 PSD，再运行快速导出。"); return;
        }
        path=doc.fullName.fsName;
    }
    request.encoding="UTF-8";
    if (!request.open("w")) { alert("无法传递文档路径。"); return; }
    request.write(path);
    request.close();
    if (!program.exists || !program.execute()) alert("未能启动物品快速导出。");
})();
