# Socket Network Chatroom

一个用于实践 Socket 编程和基础 Client/Server 网络通信的课程项目，包含 WPF 客户端、WPF 服务端和共享网络核心库。

## 💬 Overview

项目的主要通信链路使用 TCP。服务端监听指定 IPv4 地址与端口，为每个客户端维护会话，并负责频道成员同步、群聊、私聊、昵称更新、创建或退出频道等消息路由。客户端在后台接收数据包，再通过 WPF `Dispatcher` 切回 UI 线程更新频道列表、成员列表和聊天气泡。

UDP 页面是独立的无连接报文实验：客户端向目标地址发送一条 UTF-8 数据报，服务端在指定端口接收并显示来源。它没有可靠传输、会话或聊天室语义，README 不把这部分描述成完整聊天协议。

## 📷 Screenshots

服务端界面用于启动 TCP/UDP 监听、查看频道与成员树，并观察连接和消息日志。

![服务端控制台](docs/screenshots/server-console-activity.png)

客户端界面展示频道、在线成员和聊天记录，并支持在频道成员之间发送私聊消息。

![客户端频道聊天](docs/screenshots/client-channel-chat.png)

![客户端私聊](docs/screenshots/client-private-chat.png)

更多截图保存在 [`docs/screenshots`](docs/screenshots) 中。

## Tech Stack

| 部分 | 技术 |
| --- | --- |
| Runtime | .NET 8、C# |
| UI | WPF |
| TCP | `TcpListener`、`TcpClient`、`NetworkStream` |
| UDP | `UdpClient` |
| 序列化 | `System.Text.Json` |
| 并发状态 | `ConcurrentDictionary`、异步收发 |

## 🧩 Project Structure

```text
NetworkExperimentApp/
├─ NetCore/       # TCP/UDP 封装、消息协议、频道与会话模型
├─ ServerApp/     # 监听控制、日志和频道监控界面
├─ ClientApp/     # 连接、频道、成员、聊天与 UDP 发送界面
└─ docs/screenshots/
```

`NetCore` 同时被客户端和服务端引用。服务端接受连接后以远端 endpoint 作为当前会话 ID，并把用户加入“世界大厅”。每个 TCP 数据包序列化为单行 JSON，末尾由换行符分帧；服务端忽略客户端传入的发送者字段，按当前连接重新填写 `SenderId` 与 `SenderName`。

## 📡 Message Protocol

`MessagePacket` 的主要字段如下。协议只用于本课程项目，没有版本协商、认证或加密层。

| 字段 | 含义 |
| --- | --- |
| `Action` | 操作类型，例如 `Login`、`RoomChat`、`PrivateChat`、`JoinRoom` |
| `SenderId` / `SenderName` | 服务端根据当前 TCP 会话填写的发送者信息 |
| `TargetId` | 目标频道或目标客户端 ID |
| `ContextRoom` | 私聊发生时所在的频道，用于客户端选择显示缓冲区 |
| `Content` | 文本内容，部分同步消息中保存嵌套 JSON |
| `Timestamp` | 数据包创建时间 |

TCP 连接建立后，服务端发送 `Login` 包并同步频道列表和世界大厅成员。客户端通过同一连接持续发送与接收。窗口关闭、远端断开或服务端停止时会释放 reader、writer 与 socket；同一会话的并发发送通过 `SemaphoreSlim` 串行化，避免多个 JSON 行交错写入。

## 🚀 Getting Started

需要 Windows 与 .NET 8 SDK。先在仓库根目录恢复并构建：

```powershell
dotnet restore .\NetworkExperimentApp.sln
dotnet build .\NetworkExperimentApp.sln -c Release
```

运行时先启动服务端，再启动一个或多个客户端：

```powershell
dotnet run --project .\ServerApp\ServerApp.csproj
dotnet run --project .\ClientApp\ClientApp.csproj
```

本机测试可使用 `127.0.0.1`，TCP 默认端口为 `8888`，UDP 示例端口为 `9999`。局域网测试时，服务端应绑定本机实际 IPv4 地址，客户端填写同一地址；Windows 防火墙可能要求允许对应端口。

## Notes and Limitations

这是局域网课程实验，不包含账号系统、身份认证、TLS、消息持久化或离线消息。频道历史只保存在服务端进程内存中，当前协议也不会在新成员加入时回放历史。服务端和客户端都假定消息是一行 JSON，因此聊天内容由 JSON 转义后传输，但协议没有长度前缀和版本号。

默认回环地址不是私人 IP，也不会连接外部服务。若跨不可信网络使用，需要另行设计认证、加密、速率限制与协议版本管理，这些不属于当前项目范围。

