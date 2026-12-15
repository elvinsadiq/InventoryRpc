namespace Inventory.Core.Abstractions;

public interface IReservationExpirer
{
    int ExpireDue(DateTimeOffset now);
}
