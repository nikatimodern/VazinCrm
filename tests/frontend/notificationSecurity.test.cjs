const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const test = require("node:test");
const vm = require("node:vm");
const root = path.join(__dirname, "../../03.EndPoints/CRM.EndPoint.FrontEnd");
const source = fs.readFileSync(path.join(root, "wwwroot/js/Layout.js"), "utf8");

test("notification text and system formatting never copy raw elements or event attributes", () => {
    const start = source.indexOf("function renderNotificationText(");
    const end = source.indexOf("function notificationChange(", start);
    const text = value => ({ nodeType: 3, textContent: value });
    const element = (tagName, childNodes, attributes = {}) => ({
        nodeType: 1, tagName, childNodes, textContent: childNodes.map(n => n.textContent).join(""),
        getAttribute: name => attributes[name] ?? null
    });
    const target = () => ({ children: [], textContent: "", appendChild(node) { this.children.push(node); }, replaceChildren() { this.children = []; } });
    const context = { document: {
        createTextNode: text,
        createElement(tag) {
            if (tag === "template") return {
                set innerHTML(_) { this.content = { childNodes: [
                    element("B", [text("safe")], { onclick: "unsafe" }),
                    element("SCRIPT", [text("unsafe")]),
                    element("IMG", [], { onerror: "unsafe" }),
                    element("SPAN", [text("invalid link")], { onclick: "unexpected()" })
                ] }; }
            };
            return { ...target(), tag };
        }
    } };
    const render = vm.runInNewContext(source.slice(start, end) + "\nrenderNotificationText", context);
    const chat = target();
    render(chat, "<b>message</b>", false);
    assert.equal(chat.textContent, "<b>message</b>");
    assert.equal(chat.children.length, 0);
    const notice = target();
    render(notice, "markup", true, true);
    assert.equal(notice.children[0].tag, "b");
    assert.equal(notice.children[0].children[0].textContent, "safe");
    assert.equal(notice.children[0].onclick, undefined);
    assert.ok(!notice.children.some(n => n.tag === "script" || n.tag === "img"));
    assert.ok(notice.children.some(n => n.textContent === "invalid link"));
});

test("non-systematic task descriptions use Razor encoding", () => {
    const view = fs.readFileSync(path.join(root, "Views/Carizo/GetAllTask.cshtml"), "utf8");
    assert.ok(view.includes("@if (item.Systematic) { @Html.Raw(item.Description) } else { @item.Description }"));
});
