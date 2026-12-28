import React, { Component } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import CheckInput from 'Components/Form/CheckInput';
import Button from 'Components/Link/Button';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import { kinds } from 'Helpers/Props';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import translate from 'Utilities/String/translate';
import styles from './MetadataMigration.css';

const providerNames = {
  openLibrary: 'Open Library',
  hardcover: 'Hardcover',
  goodreads: 'Goodreads'
};

const statusKinds = {
  matched: kinds.SUCCESS,
  migrated: kinds.SUCCESS,
  notFound: kinds.WARNING,
  alreadyInLibrary: kinds.WARNING,
  failed: kinds.DANGER
};

const columns = [
  { name: 'select', isVisible: true },
  { name: 'author', label: () => translate('Author'), isVisible: true },
  { name: 'foundAs', label: () => translate('MetadataMigrationFoundAs'), isVisible: true },
  { name: 'books', label: () => translate('Books'), isVisible: true },
  { name: 'unmatched', label: () => translate('MetadataMigrationNotMatched'), isVisible: true },
  { name: 'status', label: () => translate('Status'), isVisible: true }
];

function statusText(status) {
  return translate(`MetadataMigrationStatus${status.charAt(0).toUpperCase()}${status.slice(1)}`);
}

// Moves authors that still carry Goodreads ids to the metadata source chosen above.
// Talks to the API itself: nothing else in the application needs this state.
class MetadataMigration extends Component {

  //
  // Lifecycle

  constructor(props, context) {
    super(props, context);

    this._timeout = null;
    this._unmounted = false;

    this.state = {
      migration: null,
      error: false,
      selected: {},
      isConfirmOpen: false
    };
  }

  componentDidMount() {
    this.fetchState();
  }

  componentWillUnmount() {
    this._unmounted = true;

    if (this._timeout) {
      clearTimeout(this._timeout);
    }
  }

  //
  // Control

  fetchState = () => {
    this._timeout = null;

    createAjaxRequest({ url: '/metadatamigration', dataType: 'json' }).request
      .done((migration) => {
        if (this._unmounted) {
          return;
        }

        this.setState((state) => {
          const selected = { ...state.selected };

          // An author whose books were all found is chosen from the start, any other is a decision
          migration.items.forEach((item) => {
            if (selected[item.authorId] == null) {
              selected[item.authorId] = item.status === 'matched' && item.matchedBookCount === item.bookCount;
            }
          });

          return { migration, selected, error: false };
        });

        if (migration.running) {
          this.poll();
        }
      })
      .fail(() => {
        if (!this._unmounted) {
          this.setState({ error: true });
        }
      });
  };

  poll = () => {
    if (!this._timeout && !this._unmounted) {
      this._timeout = setTimeout(this.fetchState, 3000);
    }
  };

  post = (url, data) => {
    createAjaxRequest({
      url,
      method: 'POST',
      dataType: 'json',
      data: JSON.stringify(data || {})
    }).request
      .done(() => {
        if (this._unmounted) {
          return;
        }

        // The command starts a moment later, so show it as running right away
        this.setState((state) => ({ migration: { ...state.migration, running: true } }));
        this.poll();
      })
      .fail(() => {
        if (!this._unmounted) {
          this.setState({ error: true });
        }
      });
  };

  getSelectedIds = () => {
    const {
      migration,
      selected
    } = this.state;

    return migration.items
      .filter((item) => item.status === 'matched' && selected[item.authorId])
      .map((item) => item.authorId);
  };

  //
  // Listeners

  onPreviewPress = () => {
    this.setState({ selected: {} });
    this.post('/metadatamigration/preview');
  };

  onSelectedChange = ({ name, value }) => {
    this.setState((state) => ({ selected: { ...state.selected, [name]: value } }));
  };

  onApplyPress = () => {
    this.setState({ isConfirmOpen: true });
  };

  onConfirmApply = () => {
    this.setState({ isConfirmOpen: false });
    this.post('/metadatamigration/apply', { authorIds: this.getSelectedIds() });
  };

  onCancelApply = () => {
    this.setState({ isConfirmOpen: false });
  };

  //
  // Render

  render() {
    const {
      migration,
      error,
      selected,
      isConfirmOpen
    } = this.state;

    // Nothing to show for a library that never had Goodreads authors
    if (!migration || (migration.remaining === 0 && !migration.items.length)) {
      return null;
    }

    const target = providerNames[migration.target] || migration.target;
    const selectedCount = this.getSelectedIds().length;

    return (
      <FieldSet legend={translate('MetadataMigration')}>
        <div className={styles.info}>
          {translate('MetadataMigrationInfo', { count: migration.remaining, target })}
        </div>

        {
          error &&
            <Alert kind={kinds.DANGER}>
              {translate('MetadataMigrationRequestFailed')}
            </Alert>
        }

        {
          migration.message &&
            <Alert kind={kinds.WARNING}>
              {migration.message}
            </Alert>
        }

        {
          migration.target === 'goodreads' ?
            <Alert kind={kinds.INFO}>
              {translate('MetadataMigrationChooseSource')}
            </Alert> :
            <div className={styles.buttons}>
              <Button
                isDisabled={migration.running || migration.remaining === 0}
                onPress={this.onPreviewPress}
              >
                {translate('MetadataMigrationPreview', { target })}
              </Button>

              <Button
                kind={kinds.PRIMARY}
                isDisabled={migration.running || selectedCount === 0}
                onPress={this.onApplyPress}
              >
                {translate('MetadataMigrationApply', { count: selectedCount })}
              </Button>

              {
                migration.running &&
                  <span className={styles.progress}>
                    {translate(migration.applying ? 'MetadataMigrationApplying' : 'MetadataMigrationLookingUp', { done: migration.done, total: migration.total })}
                  </span>
              }
            </div>
        }

        {
          !!migration.items.length &&
            <Table columns={columns}>
              <TableBody>
                {
                  migration.items.map((item) => {
                    return (
                      <TableRow key={item.authorId}>
                        <TableRowCell className={styles.select}>
                          {
                            item.status === 'matched' &&
                              <CheckInput
                                name={`${item.authorId}`}
                                value={!!selected[item.authorId]}
                                isDisabled={migration.running}
                                onChange={this.onSelectedChange}
                              />
                          }
                        </TableRowCell>

                        <TableRowCell>
                          {item.authorName}
                        </TableRowCell>

                        <TableRowCell>
                          {item.newAuthorName ? `${item.newAuthorName} [${item.newForeignAuthorId}]` : ''}
                        </TableRowCell>

                        <TableRowCell>
                          {item.newForeignAuthorId ? `${item.matchedBookCount} / ${item.bookCount}` : item.bookCount}
                        </TableRowCell>

                        <TableRowCell
                          className={styles.unmatched}
                          title={item.unmatchedBooks.join('\n')}
                        >
                          {item.unmatchedBooks.slice(0, 3).join(', ')}
                          {item.unmatchedBooks.length > 3 ? ` +${item.unmatchedBooks.length - 3}` : ''}
                          {
                            item.unmatchedBooksWithFiles > 0 &&
                              <div className={styles.withFiles}>
                                {translate('MetadataMigrationWithFiles', { count: item.unmatchedBooksWithFiles })}
                              </div>
                          }
                        </TableRowCell>

                        <TableRowCell title={item.message || ''}>
                          <span className={styles[statusKinds[item.status]]}>
                            {statusText(item.status)}
                          </span>
                          {
                            item.message &&
                              <div className={styles.message}>
                                {item.message}
                              </div>
                          }
                        </TableRowCell>
                      </TableRow>
                    );
                  })
                }
              </TableBody>
            </Table>
        }

        <ConfirmModal
          isOpen={isConfirmOpen}
          kind={kinds.WARNING}
          title={translate('MetadataMigration')}
          message={translate('MetadataMigrationApplyConfirm', { count: selectedCount, target })}
          confirmLabel={translate('MetadataMigrationApply', { count: selectedCount })}
          onConfirm={this.onConfirmApply}
          onCancel={this.onCancelApply}
        />
      </FieldSet>
    );
  }
}

export default MetadataMigration;
