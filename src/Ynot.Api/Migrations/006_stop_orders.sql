-- A stop order waits until the bid falls to its stop price, then sells at the market price.
ALTER TABLE orders ADD COLUMN stop_price numeric(38,18);
ALTER TABLE orders DROP CONSTRAINT orders_type_check, ADD CONSTRAINT orders_type_check CHECK (type IN ('Market','Limit','Stop'));
ALTER TABLE orders ADD CONSTRAINT orders_stop_check CHECK ((type = 'Stop') = (stop_price IS NOT NULL));
