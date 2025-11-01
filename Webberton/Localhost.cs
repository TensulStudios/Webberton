using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

#pragma warning disable CS8618 

namespace Webberhost
{
    /// <summary>
    /// Configuration data for starting a <see cref="LocalHost"/> instance.
    /// </summary>
    public struct LocalHostStartInfo
    {
        /// <summary>
        /// The port the local host will listen on.
        /// </summary>
        public int port;

        /// <summary>
        /// Whether to yield control back after starting (currently unused).
        /// </summary>
        public bool yield;

        /// <summary>
        /// Default port for the local host (8000).
        /// </summary>
        public static int DefaultPort = 8000;

        /// <summary>
        /// Default configuration for starting a local host.
        /// </summary>
        public static LocalHostStartInfo Default = new LocalHostStartInfo()
        {
            port = DefaultPort
        };
    }

    /// <summary>
    /// Information returned after starting a <see cref="LocalHost"/>.
    /// </summary>
    public struct LocalHostReturnInfo
    {
        /// <summary>
        /// The full URL of the host.
        /// </summary>
        public string url;

        /// <summary>
        /// The port the host is running on.
        /// </summary>
        public int port;

        /// <summary>
        /// The host instance itself.
        /// </summary>
        public LocalHost host;
    }

    /// <summary>
    /// Represents an endpoint request with content and path.
    /// </summary>
    public struct LocalHostEndpoint
    {
        /// <summary>
        /// The raw content of the HTTP request.
        /// </summary>
        public string content;

        /// <summary>
        /// The requested path.
        /// </summary>
        public string path;
    }

    /// <summary>
    /// A simple local HTTP server that can register endpoints and return responses.
    /// </summary>
    public class LocalHost
    {
        /// <summary>
        /// TCP listener that accepts client connections.
        /// </summary>
        private TcpListener listener;

        /// <summary>
        /// Indicates whether the server is running.
        /// </summary>
        private bool running;

        /// <summary>
        /// Dictionary of string-returning endpoint handlers, keyed by path.
        /// </summary>
        private readonly Dictionary<string, Func<LocalHostEndpoint, string>> endpoints = new Dictionary<string, Func<LocalHostEndpoint, string>>();

        /// <summary>
        /// Dictionary of void-returning endpoint handlers, keyed by path.
        /// </summary>
        private readonly Dictionary<string, Action<LocalHostEndpoint>> endpointFuncs = new Dictionary<string, Action<LocalHostEndpoint>>();

        /// <summary>
        /// Creates a new <see cref="LocalHost"/> instance.
        /// </summary>
        public static LocalHost Create()
        {
            return new LocalHost();
        }

        /// <summary>
        /// Starts the local host with the given <see cref="LocalHostStartInfo"/>.
        /// </summary>
        /// <param name="startInfo">Configuration for starting the server.</param>
        public void Start(LocalHostStartInfo startInfo)
        {
            Run(startInfo.port);
        }

        /// <summary>
        /// Adds a new endpoint with a string-returning handler function.
        /// </summary>
        /// <param name="endpoint">The path of the endpoint.</param>
        /// <param name="function">The function to handle requests.</param>
        public void AddEndpoint(string endpoint, Func<LocalHostEndpoint, string> function)
        {
            endpoints[endpoint] = function;
        }

        /// <summary>
        /// Adds a new endpoint with a void-returning handler action.
        /// </summary>
        /// <param name="endpoint">The path of the endpoint.</param>
        /// <param name="function">The action to handle requests.</param>
        public void AddEndpointFunction(string endpoint, Action<LocalHostEndpoint> function)
        {
            endpointFuncs[endpoint] = function;
        }

        /// <summary>
        /// Runs the TCP listener on the specified port.
        /// </summary>
        /// <param name="port">The port to bind to.</param>
        private void Run(int port)
        {
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            running = true;

            Task.Run(async () =>
            {
                while (running)
                {
                    var client = await listener.AcceptTcpClientAsync();
                    _ = HandleClient(client);
                }
            });
        }

        /// <summary>
        /// Handles an incoming TCP client request and writes a response.
        /// </summary>
        /// <param name="client">The connected client.</param>
        private async Task HandleClient(TcpClient client)
        {
            using (client)
            using (var stream = client.GetStream())
            {
                var buffer = new byte[4096];
                int bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length);
                var requestText = Encoding.UTF8.GetString(buffer, 0, bytesRead);

                var requestLine = requestText.Split('\n')[0];
                var parts = requestLine.Split(' ');
                var path = parts.Length > 1 ? parts[1] : "/";

                string body;
                if (endpoints.TryGetValue(path, out var handler))
                {
                    body = handler(new LocalHostEndpoint
                    {
                        content = requestText,
                        path = path
                    });
                }
                else if (path == "/endpoints")
                {
                    string allEndpoints = "";
                    foreach (var endpoint in endpoints.Keys)
                    {
                        allEndpoints = allEndpoints + endpoint + ", \r\n";
                    }
                    body = allEndpoints;
                }
                else if (endpointFuncs.TryGetValue(path, out var handler2))
                {
                    handler2(new LocalHostEndpoint
                    {
                        content = requestText,
                        path = path
                    });
                    body = "ok";
                }
                else
                {
                    body = "Invalid endpoint.";
                }

                var response = "HTTP/1.1 200 OK\r\n" +
                               "Content-Type: text/html; charset=UTF-8\r\n" +
                               $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n" +
                               "\r\n" +
                               body;

                var responseBytes = Encoding.UTF8.GetBytes(response);
                await stream.WriteAsync(responseBytes, 0, responseBytes.Length);
            }
        }

        /// <summary>
        /// Stops the local host and closes the listener.
        /// </summary>
        public void Stop()
        {
            running = false;
            listener.Stop();
        }
    }
}
