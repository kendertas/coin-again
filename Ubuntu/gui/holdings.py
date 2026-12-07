SORT_FIELDS = ("pair", "qty", "spotPrice", "waUnrealized")


class HoldingsSort:
    def __init__(self, field=None):
        self.field = field
        self.descending = False

    def select(self, field):
        self.descending = field == self.field and not self.descending
        self.field = field

    def order(self, rows):
        if self.field is None:
            return rows

        def market(row):
            return (row["asset"] + "/" + row["currency"]).casefold()

        if self.field == "pair":
            return sorted(rows, key=market, reverse=self.descending)
        prop = {"qty": "quantity", "spotPrice": "price", "waUnrealized": "gain"}[self.field]

        def numeric_key(row):
            value = row[prop]
            if value is None:
                return (True, 0, market(row))
            return (False, -value if self.descending else value, market(row))

        return sorted(rows, key=numeric_key)
