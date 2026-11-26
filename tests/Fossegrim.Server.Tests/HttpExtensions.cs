using System.Net.Http.Json;

namespace Fossegrim.Server.Tests;

internal static class HttpExtensions
{
	public static Task<HttpResponseMessage> Post(this HttpClient client, string path, object? body = null) =>
		client.PostAsync(path, body is null ? null : JsonContent.Create(body), TestContext.Current.CancellationToken);

	public static Task<HttpResponseMessage> Put(this HttpClient client, string path, object body) =>
		client.PutAsJsonAsync(path, body, TestContext.Current.CancellationToken);

	public static Task<HttpResponseMessage> Patch(this HttpClient client, string path, object body) =>
		client.PatchAsJsonAsync(path, body, TestContext.Current.CancellationToken);

	public static Task<HttpResponseMessage> Delete(this HttpClient client, string path) =>
		client.DeleteAsync(path, TestContext.Current.CancellationToken);

	public static async Task<T> Get<T>(this HttpClient client, string path)
	{
		using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
		return await response.Read<T>();
	}

	public static async Task<T> Read<T>(this HttpResponseMessage response)
	{
		response.EnsureSuccessStatusCode();
		var value = await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken);
		return value!;
	}

	public static Task<string> Text(this HttpResponseMessage response) =>
		response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
}
