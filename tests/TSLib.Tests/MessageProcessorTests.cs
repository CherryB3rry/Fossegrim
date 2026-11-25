using System.Text;
using TSLib.Messages;

namespace TSLib.Tests;

public class MessageProcessorTests
{
	/// <summary>The server refuses a connection this way. The event code casts the array to its real type.</summary>
	[Fact]
	public void ErrorWithoutReturnCodeIsANotification()
	{
		var processor = new AsyncMessageProcessor(MessageHelper.GetToClientNotificationType);

		var notification = processor.PushMessage(Encoding.UTF8.GetBytes(@"error id=520 msg=invalid\sserver\spassword"));

		var errors = Assert.IsType<CommandError[]>(notification?.Notifications);
		Assert.Equal("invalid server password", Assert.Single(errors).Message);
	}
}
