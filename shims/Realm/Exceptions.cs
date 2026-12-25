namespace Realms.Exceptions;

public class RealmException(string message) : Exception(message);

public class RealmInvalidTransactionException(string message) : RealmException(message);

public class RealmInvalidObjectException(string message) : RealmException(message);

public class RealmObjectManagedByAnotherRealmException(string message) : RealmException(message);

public class RealmDuplicatePrimaryKeyValueException(string message) : RealmException(message);
